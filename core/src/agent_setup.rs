//! Local folder integration. Only the desktop UI and the explicit folder command
//! can install executable hooks. MCP, imports and sync cannot request file writes.
mod files;
#[cfg(test)]
mod tests;

use crate::{CoreError, ProjectStore, db};
use rusqlite::{Connection, OptionalExtension, params};
use serde::{Deserialize, Serialize};
use serde_json::{Value, json};
use std::path::Path;

type Result<T> = std::result::Result<T, CoreError>;

#[derive(Serialize, uniffi::Record)]
pub struct ProjectFolder {
    pub path: String,
    pub codex: bool,
    pub claude: bool,
}

// Keep the exact fragments we own so upgrades and unlinks don't guess which
// entries in the user's files they may replace. No other configuration is saved.
#[derive(Serialize, Deserialize, Default)]
struct Setup {
    link: String,
    created: Vec<String>,
    codex: Option<Client>,
    claude: Option<Client>,
}

#[derive(Serialize, Deserialize)]
struct Client {
    instructions: String,
    server: Value,
    hooks: Value,
}

fn settings(conn: &Connection, id: &str) -> Result<(String, Setup)> {
    let row = conn
        .query_row(
            "SELECT r.path, s.settings FROM project_repository r LEFT JOIN project_agent_setup s USING(project_id)
         WHERE project_id=?1",
            [id],
            |row| Ok((row.get::<_, String>(0)?, row.get::<_, Option<String>>(1)?)),
        )
        .optional()?;
    let (path, setup) = row.unwrap_or_default();
    let setup = setup
        .map(|s| serde_json::from_str(&s).map_err(|_| CoreError::invalid("Invalid local agent settings.")))
        .transpose()?
        .unwrap_or_default();
    Ok((path, setup))
}

fn folder(path: &str) -> Result<String> {
    let path = Path::new(path.trim());
    if path.as_os_str().is_empty() {
        return Ok(String::new());
    }
    if !path.is_absolute() || !path.is_dir() || path.parent().is_none() {
        return Err(CoreError::invalid("Choose an existing project folder using its full path."));
    }
    let canonical = path.canonicalize()?;
    if canonical.parent().is_none() {
        return Err(CoreError::invalid("Choose a project folder below the drive root."));
    }
    let text = canonical.to_str().ok_or_else(|| CoreError::invalid("The folder path must be UTF-8."))?;
    #[cfg(windows)]
    let text = text
        .strip_prefix(r"\\?\")
        .filter(|s| Path::new(s).is_absolute() && !s.starts_with("UNC"))
        .ok_or_else(|| CoreError::invalid("Choose a folder on a local drive."))?;
    Ok(text.to_owned())
}

#[uniffi::export]
impl ProjectStore {
    pub fn project_folder(&self, project_id: String) -> Result<ProjectFolder> {
        let conn = self.connection();
        db::project(&conn, &project_id)?;
        let (path, setup) = settings(&conn, &project_id)?;
        Ok(ProjectFolder { path, codex: setup.codex.is_some(), claude: setup.claude.is_some() })
    }

    pub fn set_project_folder(
        &self,
        project_id: String,
        path: String,
        codex: bool,
        claude: bool,
        executable: String,
    ) -> Result<()> {
        let mut conn = self.connection();
        let tx = db::write(&mut conn)?;
        let project = db::project(&tx, &project_id)?;
        save(tx, &project, ProjectFolder { path, codex, claude }, executable)
    }
}

/// Only the desktop import dialog can request creation and installation together.
pub(crate) fn import_project(
    store: &ProjectStore,
    name: String,
    key: String,
    mut selected: ProjectFolder,
    executable: String,
) -> Result<crate::Project> {
    selected.path = folder(&selected.path)?;
    if selected.path.is_empty() {
        return Err(CoreError::invalid("Choose a project folder."));
    }
    let mut conn = store.connection();
    let tx = db::write(&mut conn)?;
    let existing = tx
        .query_row(
            "SELECT p.name,p.key FROM project p LEFT JOIN project_repository r ON p.id=r.project_id
             WHERE r.path=?1 OR p.name=?2 COLLATE NOCASE ORDER BY r.path=?1 DESC LIMIT 1",
            params![selected.path, name.trim()],
            |row| Ok((row.get::<_, String>(0)?, row.get::<_, String>(1)?)),
        )
        .optional()?;
    if let Some((name, key)) = existing {
        return Err(CoreError::invalid(format!(
            "This name or folder already belongs to {name} ({key}). Check Manage Projects or choose another name or folder."
        )));
    }
    let draft = crate::NewProject { key, ..crate::NewProject::named(name) };
    let project = crate::store::insert_project(&tx, draft)?;
    save(tx, &project, selected, executable)?;
    Ok(project)
}

pub(crate) fn save(
    tx: db::Write<'_>,
    project: &crate::Project,
    selected: ProjectFolder,
    executable: String,
) -> Result<()> {
    let ProjectFolder { path, codex, claude } = selected;
    let path = folder(&path)?;
    let project_id = project.id.clone();
    let (old_path, old) = settings(&tx, &project_id)?;
    let same = Path::new(&old_path) == Path::new(&path);
    let mut next = Setup::default();
    if !path.is_empty() && (codex || claude) {
        if !Path::new(&executable).is_absolute() || !Path::new(&executable).is_file() {
            return Err(CoreError::invalid("The bundled openboard command is missing. Check the installation."));
        }
        let store = tx
            .path()
            .filter(|s| !s.is_empty())
            .ok_or_else(|| CoreError::invalid("Agent setup requires a saved board."))?;
        next.link = if same && !old.link.is_empty() { old.link.clone() } else { uuid::Uuid::new_v4().to_string() };
        let build = |name| client(name, &project.key, &next.link, &executable, store);
        next.codex = codex.then(|| build("codex")).transpose()?;
        next.claude = claude.then(|| build("claude")).transpose()?;
    }
    let mut changes = files::Plan::default();
    if same {
        changes.prepare(&path, &old, &mut next)?;
    } else {
        changes.prepare(&old_path, &old, &mut Setup::default())?;
        changes.prepare(&path, &Setup::default(), &mut next)?;
    }
    if next.link != old.link && !old.link.is_empty() {
        tx.execute("DELETE FROM project_agent_setup WHERE project_id=?1", [&project_id])?;
    }
    crate::store::linked_repository(&tx, &project_id, (!path.is_empty()).then_some(path))?;
    if !next.link.is_empty() {
        tx.execute(
            "INSERT INTO project_agent_setup(project_id,link,settings) VALUES (?1,?2,?3)
                        ON CONFLICT(project_id) DO UPDATE SET settings=excluded.settings",
            params![project_id, next.link, serde_json::to_string(&next).unwrap()],
        )?;
        tx.execute(
            "DELETE FROM agent_pending WHERE link=?1 AND ((client='codex' AND NOT ?2) OR (client='claude' AND NOT ?3))",
            params![next.link, codex, claude],
        )?;
    }
    changes.apply(|| tx.commit())
}

pub(crate) fn folder_command(store: &ProjectStore, words: &[String]) -> Result<Value> {
    let (key, path, clients) = match words {
        [key, path] => (key, path, "both"),
        [key, path, flag, clients]
            if flag == "--agents" && matches!(clients.as_str(), "both" | "codex" | "claude" | "none") =>
        {
            (key, path, clients.as_str())
        }
        _ => return Err(CoreError::invalid("Use folder PROJECT PATH [--agents both|codex|claude|none].")),
    };
    let project = crate::agent::project_by_key(store, key)?;
    let exe = std::env::args()
        .next()
        .map(std::path::PathBuf::from)
        .filter(|p| p.is_absolute() && p.is_file())
        .unwrap_or(std::env::current_exe()?);
    store.set_project_folder(
        project.id.clone(),
        path.clone(),
        matches!(clients, "both" | "codex"),
        matches!(clients, "both" | "claude"),
        exe.to_string_lossy().into_owned(),
    )?;
    Ok(json!(store.project_folder(project.id)?))
}

fn client(name: &str, key: &str, link: &str, exe: &str, store: &str) -> Result<Client> {
    let instructions = format!(
        "<!-- OpenBoard {link} -->\n\
## OpenBoard project {key}\n\
When folders are nested, follow only the OpenBoard instructions closest to the working folder.\n\
Use the openboard MCP server for project {key} as {name}. At the start of project work, list_tasks and read the relevant get_task. \
Check for duplicates and blockers, then claim_task before working. Keep the claim key private and never force a claim.\n\
Use update_task with append_notes at milestones and before finishing work. Record changes, tests, decisions and next steps. \
Flag unresolved decisions as questions, never as approvals. Mark blocked work blocked with your agent and claim. \
Mark verified completed work done or release unfinished work when handing it back. Skip purely conversational turns. \
If OpenBoard is unavailable, report the unsaved update to the user.\n\
<!-- /OpenBoard {link} -->"
    );
    let mut args = vec!["mcp"];
    let mut hook_args = vec![exe, "agent-hook", link, name];
    if Path::new(store) != crate::cli::default_store_path() {
        args.extend(["--store", store]);
        hook_args.extend(["--store", store]);
    }
    let server = json!({"command":exe, "args":args});
    let command = hook_command(&hook_args)?;
    let handler = json!({"type":"command","command":command,"timeout":8});
    let hooks = json!({
        "SessionStart":{"hooks":[handler]},
        "PostToolUse":{"matcher":"^(apply_patch|Edit|Write|MultiEdit|NotebookEdit|mcp__openboard__(update_task|create_task|create_tasks|release_task))$","hooks":[handler]},
        "Stop":{"hooks":[handler]}
    });
    Ok(Client { instructions, server, hooks })
}

fn hook_command(args: &[&str]) -> Result<String> {
    if args.iter().any(|arg| arg.contains(['\n', '\r'])) {
        return Err(CoreError::invalid("Unsupported line break in command path."));
    }
    #[cfg(windows)]
    {
        // The outer shell can be cmd, PowerShell or Git Bash. Keep interpolation
        // out of the double-quoted command, then quote each PowerShell literal.
        fn literal(arg: &str) -> String {
            let mut text = String::new();
            for ch in arg.chars() {
                match ch {
                    '\\' => text.push('/'),
                    '\'' => text.push_str("''"),
                    '"' | '$' | '%' | '!' | '\u{60}' | '’' | '‘' | '“' | '”' => {
                        text.push_str(&format!("'+[char]{}+'", ch as u32));
                    }
                    _ => text.push(ch),
                }
            }
            if text.contains("'+[char]") { format!("('{text}')") } else { format!("'{text}'") }
        }
        let words = args.iter().map(|arg| literal(arg)).collect::<Vec<_>>();
        Ok(format!("powershell.exe -NoProfile -NonInteractive -Command \"& {}\"", words.join(" ")))
    }
    #[cfg(not(windows))]
    Ok(args.iter().map(|arg| format!("'{}'", arg.replace('\'', "'\\''"))).collect::<Vec<_>>().join(" "))
}

pub(crate) fn hook(store: &ProjectStore, args: &[String], event: &Value) -> Result<Value> {
    let [link, client] = args else { return Ok(json!({})) };
    let Some(session) = event["session_id"].as_str().filter(|s| !s.is_empty()) else { return Ok(json!({})) };
    let conn = store.connection();
    let project = conn
        .query_row(
            "SELECT p.id,p.key FROM project p JOIN project_agent_setup s ON p.id=s.project_id
         WHERE s.link=?1 AND NOT p.archived",
            [link],
            |row| Ok((row.get::<_, String>(0)?, row.get::<_, String>(1)?)),
        )
        .optional()?;
    let Some((id, key)) = project else { return Ok(json!({})) };
    let (root, setup) = settings(&conn, &id)?;
    let enabled = match client.as_str() {
        "codex" => setup.codex.is_some(),
        "claude" => setup.claude.is_some(),
        _ => false,
    };
    let Some(cwd) = event["cwd"].as_str().and_then(|dir| folder(dir).ok()) else { return Ok(json!({})) };
    let cwd = Path::new(&cwd);
    let root = Path::new(&root);
    if !enabled || !cwd.starts_with(root) {
        return Ok(json!({}));
    }
    // Both clients can load ancestor hooks. Paths saved by folder() are canonical.
    // A nested project owns its subtree, even when its own hooks are turned off.
    if cwd != root {
        let mut paths = conn.prepare(
            "SELECT r.path FROM project_repository r JOIN project p ON r.project_id=p.id WHERE NOT p.archived",
        )?;
        for path in paths.query_map([], |row| row.get::<_, String>(0))? {
            let path = path?;
            let child = Path::new(&path);
            if child != root && child.starts_with(root) && cwd.starts_with(child) {
                return Ok(json!({}));
            }
        }
    }
    let identity = params![link, client, session];
    let clear = "DELETE FROM agent_pending WHERE link=?1 AND client=?2 AND session=?3";
    match event["hook_event_name"].as_str() {
        Some("SessionStart") => {
            conn.execute("DELETE FROM agent_pending WHERE at<?1", [db::now_millis() - 7 * 86400000])?;
            return Ok(json!({"hookSpecificOutput":{"hookEventName":"SessionStart",
                "additionalContext":format!("OpenBoard project {key}. Use list_tasks for {key} before project work. Claim relevant tasks as {client} and save milestones, decisions and handover notes through openboard MCP.")}}));
        }
        Some("PostToolUse") => {
            let tool = event["tool_name"].as_str().unwrap_or_default();
            if matches!(tool, "apply_patch" | "Write" | "Edit" | "MultiEdit" | "NotebookEdit") {
                conn.execute(
                    "INSERT OR REPLACE INTO agent_pending VALUES (?1,?2,?3,?4)",
                    params![link, client, session, db::now_millis()],
                )?;
            } else if matches!(
                tool,
                "mcp__openboard__update_task"
                    | "mcp__openboard__release_task"
                    | "mcp__openboard__create_task"
                    | "mcp__openboard__create_tasks"
            ) {
                let input = &event["tool_input"];
                let output = &event["tool_response"];
                let matches = input["project"].as_str() == Some(&key)
                    || input["id"].as_str().is_some_and(|id| id.starts_with(&format!("{key}-")));
                if matches
                    && !output.is_null()
                    && output["isError"] != true
                    && output["is_error"] != true
                    && output["error"].is_null()
                {
                    conn.execute(clear, identity)?;
                }
            }
        }
        Some("Stop") if conn.execute(clear, identity)? > 0 && event["stop_hook_active"] != true => {
            return Ok(
                json!({"decision":"block","reason":format!("Edits in {key} have no matching OpenBoard update. Save progress, verification, open decisions and next steps on the relevant {key} task via openboard MCP. If already recorded or unavailable, avoid duplicate entries and finish, noting any unsaved progress.")}),
            );
        }
        _ => {}
    }
    Ok(json!({}))
}
