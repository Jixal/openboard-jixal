//! Only the local desktop can dispatch. Neither sync nor MCP can enqueue work.
use super::*;
use rusqlite::{OptionalExtension, params};
use serde_json::Value;

impl ProjectStore {
    pub(crate) fn project_chat(&self, project: String) -> Result<Vec<Value>, CoreError> {
        let conn = self.connection();
        let mut query = conn.prepare(
            "SELECT c.seq,c.task_id,t.number,c.agent,c.prompt,c.started,c.outcome,c.reply,c.codex_thread_id
             FROM project_chat c JOIN task t ON t.id=c.task_id
             WHERE t.project_id=?1 AND t.archived_at IS NULL ORDER BY c.seq DESC LIMIT 100",
        )?;
        let mut rows = query.query_map([project], chat_turn)?.collect::<Result<Vec<_>, _>>()?;
        rows.reverse();
        Ok(rows)
    }

    /// Link the CLI's thread.started event immediately, even if the turn is later cancelled.
    /// An older turn can also be linked once after an exact local session match.
    pub(crate) fn link_codex_thread(&self, seq: i64, thread_id: String) -> Result<(), CoreError> {
        let thread_id = uuid::Uuid::parse_str(&thread_id)
            .ok()
            .filter(|id| !id.is_nil())
            .ok_or_else(|| CoreError::invalid("Invalid Codex thread ID."))?
            .to_string();
        let changed = self.connection().execute(
            "UPDATE project_chat SET codex_thread_id=?1 WHERE seq=?2 AND agent='codex'
             AND (codex_thread_id IS NULL OR codex_thread_id=?1)",
            params![thread_id, seq],
        )?;
        if changed == 0 {
            return Err(CoreError::invalid("Could not match the Codex thread to this turn."));
        }
        Ok(())
    }

    pub(crate) fn start_chat(
        &self,
        project: String,
        task_id: Option<String>,
        agent: String,
        prompt: String,
        claim: String,
        continue_seq: Option<i64>,
    ) -> Result<Value, CoreError> {
        let prompt = required_text(&prompt, "Message")?;
        let claim = normalize_claim_key(&claim)?;
        if !matches!(agent.as_str(), "codex" | "claude") || prompt.len() > 64_000 {
            return Err(CoreError::invalid("Choose a supported agent and a shorter message."));
        }
        let mut conn = self.connection();
        let tx = db::write(&mut conn)?;
        if db::project(&tx, &project)?.archived {
            return Err(CoreError::invalid("Restore this project before starting work."));
        }
        let thread_id: Option<String> = if agent == "codex" && task_id.is_some() {
            // Look past the 100 messages shown in the UI. A selected Codex reply
            // identifies a specific conversation, even on older multi-thread tasks.
            let found = tx
                .query_row(
                    "SELECT codex_thread_id FROM project_chat WHERE task_id=?1 AND agent='codex'
                 AND (?2 IS NULL OR seq=?2) ORDER BY seq DESC LIMIT 1",
                    params![task_id, continue_seq],
                    |row| row.get::<_, Option<String>>(0),
                )
                .optional()?;
            match found {
                Some(Some(id)) => Some(id),
                None if continue_seq.is_none() => None,
                _ => {
                    return Err(CoreError::invalid(
                        "No saved Codex thread for this reply. Choose another reply or New task.",
                    ));
                }
            }
        } else {
            None
        };
        let task = if let Some(id) = task_id {
            let task = db::task(&tx, &id)?;
            if task.project_id != project {
                return Err(CoreError::invalid("This task belongs to another project."));
            }
            task
        } else {
            let lane = db::first_lane_with_status(&tx, &project, TaskStatus::Doing)?
                .ok_or_else(|| CoreError::invalid("Add an In Progress lane before starting work."))?;
            let title = prompt.lines().next().unwrap_or_default().chars().take(96).collect();
            insert_task(&tx, lane, title, true, "chat")?
        };
        let task = claim_task_in(&tx, &task.id, agent.clone(), Some(claim), false, "chat")?;
        append_chat_note(&tx, &task, "Request", &prompt, "chat")?;
        tx.execute(
            "INSERT INTO project_chat(task_id,agent,prompt,started,codex_thread_id) VALUES (?1,?2,?3,?4,?5)",
            params![task.id, agent, prompt, db::now_millis(), thread_id],
        )?;
        let turn = tx.query_row(
            "SELECT seq,task_id,?1,agent,prompt,started,outcome,reply,codex_thread_id FROM project_chat WHERE seq=last_insert_rowid()",
            [task.number],
            chat_turn,
        )?;
        tx.commit()?;
        Ok(turn)
    }

    pub(crate) fn finish_chat(&self, seq: i64, claim: String, outcome: String, reply: String) -> Result<(), CoreError> {
        if !matches!(outcome.as_str(), "replied" | "failed" | "stopped") {
            return Err(CoreError::invalid("Unknown chat result."));
        }
        let mut conn = self.connection();
        let tx = db::write(&mut conn)?;
        let (id, agent): (String, String) =
            tx.query_row("SELECT task_id,agent FROM project_chat WHERE seq=?1 AND outcome='running'", [seq], |row| {
                Ok((row.get(0)?, row.get(1)?))
            })?;
        let task = db::task(&tx, &id)?;
        // Never release or overwrite work another session took over mid-run.
        if task.agent == agent && task.agent_session.holds() && task.agent_claim == claim {
            append_chat_note(&tx, &task, &format!("{agent} · {outcome}"), &reply, &agent)?;
            set_agent(&tx, &task, &agent, AgentSession::Idle, "", "chat")?;
        }
        tx.execute("UPDATE project_chat SET outcome=?1,reply=?2 WHERE seq=?3", params![outcome, reply, seq])?;
        tx.commit()?;
        Ok(())
    }
}

fn append_chat_note(
    conn: &Connection,
    task: &TaskItem,
    title: &str,
    message: &str,
    actor: &str,
) -> Result<(), CoreError> {
    let mut edited = task.clone();
    if !edited.notes.is_empty() {
        edited.notes.push_str("\n\n");
    }
    edited.notes.push_str(&format!("**{title}**\n\n{message}"));
    write_task_edit(conn, task, edited, false, actor)?;
    Ok(())
}

fn chat_turn(row: &rusqlite::Row<'_>) -> rusqlite::Result<Value> {
    Ok(json!({"seq":row.get::<_,i64>(0)?, "task_id":row.get::<_,String>(1)?,
        "number":row.get::<_,i64>(2)?, "agent":row.get::<_,String>(3)?,
        "prompt":row.get::<_,String>(4)?, "started":row.get::<_,i64>(5)?,
        "outcome":row.get::<_,String>(6)?, "reply":row.get::<_,String>(7)?,
        "codex_thread_id":row.get::<_,Option<String>>(8)?}))
}
