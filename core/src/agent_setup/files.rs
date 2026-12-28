//! Plan every merge before touching the working tree, then replace files atomically.
use super::{Client, CoreError, Result, Setup};
use serde_json::{Value, json};
use std::{
    fs,
    io::Write,
    path::{Path, PathBuf},
};

struct Change {
    path: PathBuf,
    before: Option<String>,
    after: Option<String>,
}

#[derive(Default)]
pub(super) struct Plan(Vec<Change>);

fn conflict() -> CoreError {
    CoreError::invalid("Conflicting or edited OpenBoard settings. Review the file and try again.")
}

fn check_path(path: &Path) -> Result<()> {
    match fs::symlink_metadata(path) {
        Ok(meta) => {
            #[cfg(windows)]
            let redirected = std::os::windows::fs::MetadataExt::file_attributes(&meta) & 0x400 != 0;
            #[cfg(not(windows))]
            let redirected = meta.is_symlink();
            if redirected {
                return Err(CoreError::invalid(format!("Refusing a redirected path: {}", path.display())));
            }
        }
        Err(e) if e.kind() == std::io::ErrorKind::NotFound => {}
        Err(e) => return Err(e.into()),
    }
    Ok(())
}

fn read(path: &Path) -> Result<Option<String>> {
    check_path(path.parent().unwrap())?;
    check_path(path)?;
    match fs::read_to_string(path) {
        Ok(text) => Ok(Some(text)),
        Err(e) if e.kind() == std::io::ErrorKind::NotFound => Ok(None),
        Err(e) => Err(CoreError::invalid(format!("Cannot read {}: {e}", path.display()))),
    }
}

impl Plan {
    pub(super) fn prepare(&mut self, root: &str, old: &Setup, next: &mut Setup) -> Result<()> {
        if old.link.is_empty() && next.link.is_empty() {
            return Ok(());
        }
        let root = Path::new(root);
        check_path(root)?;
        if !root.is_dir() {
            return Err(CoreError::invalid(format!("Reconnect the previous folder first: {}", root.display())));
        }
        for (names, before, after) in [
            (["AGENTS.md", ".codex/config.toml", ".codex/hooks.json"], old.codex.as_ref(), next.codex.as_ref()),
            (["CLAUDE.md", ".mcp.json", ".claude/settings.local.json"], old.claude.as_ref(), next.claude.as_ref()),
        ] {
            if before.is_none() && after.is_none() {
                continue;
            }
            for name in names {
                let path = root.join(name);
                let original = read(&path)?;
                let created = original.is_none() || old.created.iter().any(|n| n == name);
                if created && after.is_some() {
                    next.created.push(name.into());
                }
                if original.is_none() && after.is_none() {
                    continue;
                }
                let input = original.as_deref().unwrap_or_default();
                let output = match name {
                    ".codex/config.toml" => toml(input, before, after),
                    ".mcp.json" => merge_json(input, before, after, true),
                    _ if name.ends_with(".json") => merge_json(input, before, after, false),
                    _ => block(
                        input,
                        before.map(|c| c.instructions.as_str()),
                        after.map(|c| c.instructions.as_str()),
                        "<!-- OpenBoard ",
                    ),
                }
                .map_err(|e| CoreError::invalid(format!("{}: {e}", path.display())))?;
                let empty = output.is_empty() || (name.ends_with(".json") && output.trim() == "{}");
                let updated = (!(empty && created && after.is_none())).then_some(output);
                if original != updated {
                    self.0.push(Change { path, before: original, after: updated });
                }
            }
        }
        Ok(())
    }

    pub(super) fn apply(self, commit: impl FnOnce() -> Result<()>) -> Result<()> {
        let mut applied = 0;
        let result = self
            .0
            .iter()
            .try_for_each(|change| {
                change.write(false)?;
                applied += 1;
                Ok(())
            })
            .and_then(|()| commit());
        if let Err(error) = result {
            let mut failed = vec![];
            for change in self.0[..applied].iter().rev() {
                if change.write(true).is_err() {
                    failed.push(change.path.display().to_string());
                }
            }
            if failed.is_empty() {
                return Err(error);
            }
            return Err(CoreError::invalid(format!("{error} Could not restore {}.", failed.join(", "))));
        }
        Ok(())
    }
}

impl Change {
    fn write(&self, undo: bool) -> Result<()> {
        let (before, after) = if undo { (&self.after, &self.before) } else { (&self.before, &self.after) };
        let path = &self.path;
        if read(path)? != *before {
            return Err(CoreError::invalid(format!("{} changed while linking. Try again.", path.display())));
        }
        let Some(contents) = after else {
            return Ok(fs::remove_file(path)?);
        };
        let dir = path.parent().unwrap();
        fs::create_dir_all(dir)?;
        check_path(dir)?;
        let temp = dir.join(format!(".openboard-{}.tmp", uuid::Uuid::new_v4()));
        let mut file = fs::File::create_new(&temp)?;
        let result = (|| -> std::io::Result<()> {
            if before.is_some() {
                file.set_permissions(fs::metadata(path)?.permissions())?;
            }
            file.write_all(contents.as_bytes())?;
            drop(file);
            fs::rename(&temp, path)
        })();
        if let Err(e) = result {
            let _ = fs::remove_file(&temp);
            return Err(CoreError::invalid(format!("Cannot save {}: {e}", path.display())));
        }
        Ok(())
    }
}

fn block(input: &str, before: Option<&str>, after: Option<&str>, marker: &str) -> Result<String> {
    let newline = if input.contains("\r\n") { "\r\n" } else { "\n" };
    let mut out = input.to_owned();
    if let Some(old) = before {
        let body = old.replace('\n', newline);
        if let Some(start) = out.find(&body) {
            let end = start + body.len();
            if let Some(replacement) = after {
                out.replace_range(start..end, &replacement.replace('\n', newline));
                if out.matches(marker).count() != 1 {
                    return Err(conflict());
                }
                return Ok(out);
            }
            let from = out[..start].strip_suffix(&newline.repeat(2)).map_or(start, str::len);
            let to = if out[end..] == *newline { end + newline.len() } else { end };
            out.replace_range(from..to, "");
        }
    }
    if out.contains(marker) {
        return Err(conflict());
    }
    if let Some(text) = after {
        if !out.is_empty() {
            out.push_str(&newline.repeat(2));
        }
        out.push_str(&text.replace('\n', newline));
        out.push_str(newline);
    }
    Ok(out)
}

fn toml(input: &str, before: Option<&Client>, after: Option<&Client>) -> Result<String> {
    fn section(c: &Client) -> String {
        format!(
            "# OpenBoard MCP\n[mcp_servers.openboard]\ncommand = {}\nargs = {}\n# End OpenBoard MCP",
            c.server["command"], c.server["args"]
        )
    }
    let out = block(input, before.map(section).as_deref(), after.map(section).as_deref(), "# OpenBoard MCP")?;
    // Parsing the combined file catches aliases, duplicate tables, and syntax
    // errors without reformatting unrelated settings or exposing their values.
    let parsed = toml_edit::Document::parse(out.as_str()).map_err(|_| {
        CoreError::invalid("Invalid TOML or an existing mcp_servers.openboard entry. Resolve it before linking.")
    })?;
    if after.is_some() && parsed.get("mcp_servers").and_then(|v| v.get("openboard")).is_none() {
        return Err(conflict());
    }
    Ok(out)
}

fn merge_json(input: &str, before: Option<&Client>, after: Option<&Client>, server: bool) -> Result<String> {
    let mut doc: Value = if input.trim().is_empty() {
        json!({})
    } else {
        serde_json::from_str(input).map_err(|_| CoreError::invalid("Expected a valid JSON object."))?
    };
    let original = doc.clone();
    let key = if server { "mcpServers" } else { "hooks" };
    let obj = doc.as_object_mut().ok_or_else(conflict)?;
    let entries = obj.entry(key).or_insert_with(|| json!({})).as_object_mut().ok_or_else(conflict)?;
    if server {
        if let Some(existing) = entries.get("openboard")
            && Some(existing) != before.map(|c| &c.server)
        {
            return Err(conflict());
        }
        entries.remove("openboard");
        if let Some(c) = after {
            entries.insert("openboard".into(), c.server.clone());
        }
    } else {
        for event in ["SessionStart", "PostToolUse", "Stop"] {
            let groups = entries.entry(event).or_insert_with(|| json!([])).as_array_mut().ok_or_else(conflict)?;
            let index = before.and_then(|c| groups.iter().position(|g| g == &c.hooks[event]));
            if let Some(i) = index {
                groups.remove(i);
            }
            if groups.iter().any(|g| {
                g["hooks"].as_array().is_some_and(|handlers| {
                    handlers.iter().any(|h| h["command"].as_str().is_some_and(|command| command.contains("agent-hook")))
                })
            }) {
                return Err(conflict());
            }
            if let Some(c) = after {
                groups.insert(index.unwrap_or(groups.len()), c.hooks[event].clone());
            }
            if groups.is_empty() {
                entries.remove(event);
            }
        }
    }
    if entries.is_empty() {
        obj.remove(key);
    }
    if original == doc {
        return Ok(input.to_owned());
    }
    Ok(serde_json::to_string_pretty(&doc).unwrap() + "\n")
}
