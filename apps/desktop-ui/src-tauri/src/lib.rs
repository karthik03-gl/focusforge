use serde_json::Value;
use std::io::{BufRead, BufReader, Write};

const PIPE_PATH: &str = r"\\.\pipe\FocusForge.Service.v1";

#[tauri::command]
async fn get_service_health() -> Result<Value, String> {
    service_request("health.get".to_owned(), None).await
}

#[tauri::command]
async fn service_request(operation: String, payload: Option<Value>) -> Result<Value, String> {
    const ALLOWED_OPERATIONS: &[&str] = &[
        "health.get",
        "policy.getSummary",
        "policy.getDetails",
        "apps.listRunning",
        "attempts.listRecent",
        "applicationRule.upsert",
        "applicationRule.remove",
        "websiteRule.upsert",
        "websiteRule.remove",
        "category.set",
        "blocklist.import",
        "youtube.setPolicy",
        "youtube.addAllowance",
        "youtube.removeAllowance",
        "schedule.upsert",
        "schedule.remove",
        "session.start",
        "session.stop",
        "protection.setAlwaysOn",
    ];
    if !ALLOWED_OPERATIONS.contains(&operation.as_str()) {
        return Err("The desktop client does not allow this service operation.".to_owned());
    }

    tauri::async_runtime::spawn_blocking(move || {
        let mut pipe = std::fs::OpenOptions::new()
            .read(true)
            .write(true)
            .open(PIPE_PATH)
            .map_err(|error| format!("FocusForgeService is unavailable: {error}"))?;
        let request = serde_json::json!({
            "version": 1,
            "operation": operation,
            "payload": payload,
        });
        let request_line = format!("{}\n", serde_json::to_string(&request)
            .map_err(|error| format!("Could not encode service request: {error}"))?);
        pipe.write_all(request_line.as_bytes())
            .map_err(|error| format!("Could not request service health: {error}"))?;

        let mut response = String::new();
        BufReader::new(pipe)
            .read_line(&mut response)
            .map_err(|error| format!("Could not read service health: {error}"))?;
        let envelope: Value = serde_json::from_str(&response)
            .map_err(|error| format!("Service returned invalid JSON: {error}"))?;
        if envelope.get("success").and_then(Value::as_bool) != Some(true) {
            return Err(envelope.get("error").and_then(Value::as_str)
                .unwrap_or("Service rejected the request").to_owned());
        }
        envelope.get("data").cloned().ok_or_else(|| "Service response had no data".to_owned())
    })
    .await
    .map_err(|error| format!("Service request task failed: {error}"))?
}

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    tauri::Builder::default()
        .invoke_handler(tauri::generate_handler![get_service_health, service_request])
        .run(tauri::generate_context!())
        .expect("error while running FocusForge");
}
