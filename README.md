# PowerShell HTTP Server

This is a lightweight HTTP server written in C# for remote execution of PowerShell and CMD commands, and for managing files and directories via HTTP.

## Features
- **Remote Command Execution**: Run PowerShell or CMD commands with full environment integration.
- **Real-Time Output Streaming**: Stream execution output back to the client immediately as it is produced (via standard chunked transfer encoding or Server-Sent Events).
- **File Management**: Upload, download, and delete files.
- **Directory Management**: List directory contents and delete directories recursively.
- **Robust Path Handling**: Automatically creates parent directories during upload.
- **Admin Awareness**: Automatically detects privilege level and configures firewall rules when run as Administrator.

## How to Run
To start the server, run the executable with Administrator privileges (recommended for port 9000 and automatic firewall config):
- **Location**: `z:\runAdmin\publish\PowerShellServer.exe`
- **Command**: `z:\runAdmin\publish\PowerShellServer.exe`

## Server Configuration
- **Dynamic Port Selection**:
    - **Admin Mode**: Port `9000` (Binds to `http://*` and auto-configures Windows Firewall).
    - **User Mode**: Port `9001` (Restricted to localhost/local network depending on system settings).
- **Host**: `http://localhost:9000/` (Admin) or `http://localhost:9001/` (User)
- **Endpoints**:
  - `POST /run`: Execute a PowerShell or CMD command.
  - `GET /file?path={path}`: Download a file.
  - `POST /file?path={path}`: Upload a file (binary content in body).
  - `DELETE /file?path={path}`: Delete a file or directory.
  - `GET /list?path={path}`: List directory contents (returns JSON).
  - `GET /exists?path={path}`: Check if a path exists.

---

## AI Agent & Client Integration Guide
If you are an AI assistant or a remote client, you can execute commands in either traditional (blocking) or real-time streaming modes.

### 1. Traditional Execution (Blocking)
Returns the complete output and error text as a single response after execution finishes.
- **Endpoint**: `POST /run`
- **Headers**: Default content type
- **Body**: The raw command.
- **Prefixes**: Use `cmd:` for CMD commands or `ps:` for explicit PowerShell.
- **Example**:
  ```bash
  curl.exe -X POST http://localhost:9000/run -d "Get-Process"
  ```

### 2. Real-Time Raw Text Streaming
Streams stdout and stderr in real-time as they are written by the sub-process using standard HTTP Chunked Transfer Encoding.
- **Endpoint**: `POST /run?stream=true`
- **Example**:
  ```bash
  curl.exe -N -X POST "http://localhost:9000/run?stream=true" -d "ping 127.0.0.1 -n 5"
  ```

### 3. Server-Sent Events (SSE) Streaming (Highly Recommended for Agents)
Streams structured, tagged events in real-time. This allows clients to differentiate between standard output (`stdout`), standard error (`stderr`), and receive the process termination code (`exitcode`) in a single connection.
- **Endpoint**: `POST /run`
- **Headers**: `Accept: text/event-stream` (or add `?stream=true&format=sse` to the URL)
- **Example**:
  ```bash
  curl.exe -N -H "Accept: text/event-stream" -X POST "http://localhost:9000/run" -d "ping 127.0.0.1 -n 3"
  ```
- **SSE Stream Format**:
  ```text
  event: stdout
  data: Pinging 127.0.0.1 with 32 bytes of data:
  data: Reply from 127.0.0.1: bytes=32 time<1ms TTL=128

  event: stdout
  data: Reply from 127.0.0.1: bytes=32 time<1ms TTL=128

  event: exitcode
  data: 0
  ```

### 4. File Operations
- **Download**: `GET http://localhost:9000/file?path=C:\temp\data.txt`
- **Upload**: `POST http://localhost:9000/file?path=C:\temp\data.txt` (Attach raw binary in the HTTP body)
- **Delete**: `DELETE http://localhost:9000/file?path=C:\temp\data.txt`

### 5. Exploring the Filesystem
- **List Directory**: `GET http://localhost:9000/list?path=C:\Users`
  - Returns a JSON array of objects: `[ { "name": "...", "isDirectory": true/false, "size": 123, "lastModified": "..." } ]`

---

## System Maintenance & Cleanup
To declutter Microsoft applications while preserving the whitelist:
1. **Appx Removal**: Use `Z:\runAdmin\scratch\uninstall_appx.ps1` (Current User).
2. **Registry/SDK Removal**: Use `Z:\runAdmin\scratch\uninstall_registry_apps.ps1`.
   - **Recommendation**: Execute this via the Admin HTTP server to bypass permission restrictions:
     ```bash
     curl.exe -X POST http://localhost:9000/run -d "ps:powershell -File Z:\runAdmin\scratch\uninstall_registry_apps.ps1"
     ```

## Development & Publishing
To update and publish the server:
1. **Build/Publish**: `dotnet publish Z:\runAdmin\PowerShellServer.csproj -c Release -o Z:\runAdmin\publish`
2. **Hot Swap**: If the server is running as Admin, use the "Rename-and-Publish" strategy to update the executable without stopping the service manually.

---

## Security Note
This server executes arbitrary commands and allows file system access. It is restricted to `localhost` by default when run in user mode, and automatically whitelisted in the firewall for incoming connections when run in admin mode. Do not expose it to external networks without proper authentication and encryption.
