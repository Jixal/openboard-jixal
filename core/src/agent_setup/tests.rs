use super::*;
use std::{fs, path::PathBuf};

struct Temp(PathBuf);
impl Drop for Temp {
    fn drop(&mut self) {
        let _ = fs::remove_dir_all(&self.0);
    }
}

fn fixture() -> (Temp, std::sync::Arc<ProjectStore>, crate::Project) {
    let dir = Temp(std::env::temp_dir().join(format!("openboard agent's test {}", uuid::Uuid::new_v4())));
    fs::create_dir(&dir.0).unwrap();
    let store = ProjectStore::open(dir.0.join("board.sqlite").to_str().unwrap().into()).unwrap();
    let project = store.create_project("Demo project".into()).unwrap();
    (dir, store, project)
}

fn install(store: &ProjectStore, id: &str, path: &Path, codex: bool, claude: bool) -> Result<()> {
    store.set_project_folder(
        id.into(),
        path.to_str().unwrap().into(),
        codex,
        claude,
        std::env::current_exe().unwrap().to_string_lossy().into_owned(),
    )
}

fn read_json(path: &Path) -> Value {
    serde_json::from_str(&fs::read_to_string(path).unwrap()).unwrap()
}

#[test]
fn merge_repeat_move_and_unlink() {
    let (temp, store, p) = fixture();
    let root = temp.0.join("first");
    let second = temp.0.join("second");
    fs::create_dir_all(root.join(".codex")).unwrap();
    fs::create_dir_all(root.join(".claude")).unwrap();
    fs::create_dir(&second).unwrap();
    let toml = "# local preferences\r\n[mcp_servers.other]\r\ncommand = 'example'\r\n";
    let note = "# Local conventions\r\nKeep me.";
    fs::write(root.join("AGENTS.md"), note).unwrap();
    fs::write(root.join(".codex/config.toml"), toml).unwrap();
    let other = json!({"hooks":[{"type":"command","command":"other"}]});
    let existing = json!({"permissions":{"allow":[]},"hooks":{"Stop":[other]}});
    fs::write(root.join(".claude/settings.local.json"), existing.to_string()).unwrap();
    let servers = json!({"mcpServers":{"other":{"command":"other"}}});
    fs::write(root.join(".mcp.json"), servers.to_string()).unwrap();
    for _ in 0..2 {
        install(&store, &p.id, &root, true, true).unwrap();
        let setup = store.project_folder(p.id.clone()).unwrap();
        assert!(setup.codex && setup.claude);
        let instructions = fs::read_to_string(root.join("AGENTS.md")).unwrap();
        assert!(instructions.starts_with(note));
        assert_eq!(instructions.matches("## OpenBoard project").count(), 1);
        let config = fs::read_to_string(root.join(".codex/config.toml")).unwrap();
        assert!(config.starts_with(toml));
        assert_eq!(config.matches("[mcp_servers.openboard]").count(), 1);
        let hook = read_json(&root.join(".claude/settings.local.json"));
        assert_eq!(hook["hooks"]["Stop"][0], other);
        assert_eq!(hook["hooks"]["Stop"].as_array().unwrap().len(), 2);
        assert_eq!(read_json(&root.join(".mcp.json"))["mcpServers"]["openboard"]["args"][0], "mcp");
        assert!(!store.export_json().unwrap().contains("agent-hook"));
        assert!(store.set_project_repository(p.id.clone(), None).is_err());
    }
    install(&store, &p.id, &root, false, true).unwrap();
    assert_eq!(fs::read_to_string(root.join("AGENTS.md")).unwrap(), note);
    assert_eq!(fs::read_to_string(root.join(".codex/config.toml")).unwrap(), toml);
    assert!(!root.join(".codex/hooks.json").exists());
    install(&store, &p.id, &second, true, true).unwrap();
    assert_eq!(read_json(&root.join(".mcp.json")), servers);
    assert_eq!(read_json(&root.join(".claude/settings.local.json")), existing);
    assert!(!root.join("CLAUDE.md").exists());
    install(&store, &p.id, Path::new(""), false, false).unwrap();
    for name in [
        "AGENTS.md",
        "CLAUDE.md",
        ".mcp.json",
        ".codex/config.toml",
        ".codex/hooks.json",
        ".claude/settings.local.json",
    ] {
        assert!(!second.join(name).exists());
    }
    assert!(store.project_repository(p.id).unwrap().is_none());
}

#[test]
fn conflicts_leave_both_folders_and_project_unchanged() {
    let (temp, store, p) = fixture();
    let root = temp.0.join("first");
    let other = temp.0.join("other");
    fs::create_dir(&root).unwrap();
    fs::create_dir_all(other.join(".codex")).unwrap();
    install(&store, &p.id, &root, true, true).unwrap();
    let original = fs::read_to_string(root.join("AGENTS.md")).unwrap();
    let mut changed = p.clone();
    changed.name = "Changed".into();
    for (file, content) in [
        (".mcp.json", r#"{"mcpServers":{"openboard":{"command":"mine"}}}"#),
        (".mcp.json", "bad json"),
        (".codex/config.toml", "[mcp_servers.openboard]\ncommand='mine'"),
        (".codex/hooks.json", r#"{"hooks":{"Stop":"bad"}}"#),
    ] {
        fs::write(other.join(file), content).unwrap();
        let selected = ProjectFolder { path: other.to_string_lossy().into_owned(), codex: true, claude: true };
        let result = store.save_project_with_folder(
            changed.clone(),
            vec![],
            "New".into(),
            "blue".into(),
            selected,
            std::env::current_exe().unwrap().to_string_lossy().into_owned(),
        );
        assert!(result.is_err());
        assert_eq!(store.projects(false).unwrap()[0].name, p.name);
        assert!(store.labels(p.id.clone()).unwrap().is_empty());
        assert_eq!(fs::read_to_string(root.join("AGENTS.md")).unwrap(), original);
        assert_eq!(fs::read_to_string(other.join(file)).unwrap(), content);
        assert!(!other.join("AGENTS.md").exists());
        fs::remove_file(other.join(file)).unwrap();
    }
}

#[test]
fn failed_commit_restores_existing_files_and_removes_new_ones() {
    let (temp, _store, _) = fixture();
    let original = "# Prior project rules\n";
    fs::write(temp.0.join("AGENTS.md"), original).unwrap();
    let mut next = Setup {
        link: "example".into(),
        codex: Some(client("codex", "TEST", "example", "openboard", "board.sqlite").unwrap()),
        ..Default::default()
    };
    let mut plan = files::Plan::default();
    plan.prepare(temp.0.to_str().unwrap(), &Setup::default(), &mut next).unwrap();
    let result = plan.apply(|| {
        assert!(temp.0.join(".codex/hooks.json").is_file());
        Err(CoreError::invalid("simulate failed commit"))
    });
    assert!(result.is_err());
    assert_eq!(fs::read_to_string(temp.0.join("AGENTS.md")).unwrap(), original);
    assert!(!temp.0.join(".codex/config.toml").exists());
    assert!(!temp.0.join(".codex/hooks.json").exists());
}

#[test]
fn manually_edited_hook_is_never_overwritten() {
    let (temp, store, p) = fixture();
    install(&store, &p.id, &temp.0, true, false).unwrap();
    let path = temp.0.join(".codex/hooks.json");
    let mut config = read_json(&path);
    config["hooks"]["Stop"][0]["hooks"][0]["timeout"] = json!(29);
    fs::write(&path, config.to_string()).unwrap();
    assert!(install(&store, &p.id, &temp.0, true, true).is_err());
    assert_eq!(read_json(&path), config);
    assert!(!temp.0.join("CLAUDE.md").exists());
}

#[test]
fn only_innermost_project_hook_runs() {
    let (temp, store, parent) = fixture();
    let child = store.create_project("Child".into()).unwrap();
    let nested = temp.0.join("nested");
    let src = nested.join("src");
    fs::create_dir_all(&src).unwrap();
    install(&store, &parent.id, &temp.0, true, true).unwrap();
    install(&store, &child.id, &nested, true, true).unwrap();
    let start = |id: &str, client: &str, cwd: &Path| {
        let (_, setup) = settings(&store.connection(), id).unwrap();
        hook(
            &store,
            &[setup.link, client.into()],
            &json!({"cwd":cwd, "hook_event_name":"SessionStart", "session_id":"nested"}),
        )
        .unwrap()
    };
    for client in ["codex", "claude"] {
        assert_ne!(start(&parent.id, client, &temp.0), json!({}));
        assert_eq!(start(&parent.id, client, &nested), json!({}));
        assert_eq!(start(&parent.id, client, &src), json!({}));
        assert_ne!(start(&child.id, client, &src), json!({}));
    }
    install(&store, &child.id, &nested, false, false).unwrap();
    assert_eq!(start(&parent.id, "claude", &src), json!({}));
}

#[test]
fn reminder_is_scoped_to_project_client_and_session_and_runs_once() {
    let (temp, store, p) = fixture();
    install(&store, &p.id, &temp.0, true, true).unwrap();
    let (_, setup) = settings(&store.connection(), &p.id).unwrap();
    let send = |client: &str, session: &str, event: &str, tool: &str, id: &str, failed: bool| {
        hook(
            &store,
            &[setup.link.clone(), client.into()],
            &json!({
                "cwd":temp.0,"hook_event_name":event,"session_id":session,"tool_name":tool,
                "tool_input":{"id":id},"tool_response":{"isError":failed}
            }),
        )
        .unwrap()
    };
    let stop = |client, session| send(client, session, "Stop", "", "", false);
    let start = send("codex", "a", "SessionStart", "", "", false);
    assert!(start["hookSpecificOutput"]["additionalContext"].as_str().unwrap().contains(&p.key));
    let id = format!("{}-1", p.key);
    for client in ["codex", "claude"] {
        send(client, "a", "PostToolUse", "Edit", "", false);
        send(client, "a", "PostToolUse", "mcp__openboard__update_task", "OTHER-1", false);
        send(client, "a", "PostToolUse", "mcp__openboard__update_task", &id, true);
        assert_eq!(stop(client, "b"), json!({}));
    }
    send("claude", "a", "PostToolUse", "mcp__openboard__update_task", &id, false);
    assert_eq!(stop("claude", "a"), json!({}));
    assert_eq!(stop("codex", "a")["decision"], "block");
    assert_eq!(stop("codex", "a"), json!({}));
}
