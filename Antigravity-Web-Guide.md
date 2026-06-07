# Hướng dẫn cấu hình Antigravity duyệt web không giới hạn

Tài liệu này hướng dẫn cách chỉnh sửa cấu hình Antigravity để cho phép AI truy cập mọi website và tránh bị chặn.

## 1. Vị trí tệp cấu hình
Tệp cấu hình nằm tại đường dẫn:
`%USERPROFILE%\.antigravity_tools\gui_config.json`

## 2. Các thông số cần chỉnh sửa

Mở tệp `gui_config.json` bằng Notepad hoặc VS Code và thay đổi các giá trị sau:

### Kích hoạt tính năng Web
Tìm đến phần `proxy` -> `zai` -> `mcp` và đổi thành:
```json
"web_search_enabled": true,
"web_reader_enabled": true
```

### Giả lập trình duyệt (User Agent)
Tìm đến phần `user_agent_override` và dán chuỗi sau vào:
```text
Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36
```

## 3. Cách thực hiện tự động (Dành cho kỹ thuật)
Bạn có thể chạy tệp PowerShell [Configure-AntigravityWeb.ps1](./Configure-AntigravityWeb.ps1) để tự động cập nhật các thông số trên mà không cần mở file JSON.

---
**Lưu ý:**
- Sau khi chỉnh sửa, hãy khởi động lại Antigravity để thay đổi có hiệu lực.
- Nếu website vẫn bị chặn, hãy kiểm tra tệp `C:\Windows\System32\drivers\etc\hosts` để đảm bảo tên miền đó không bị trỏ về `127.0.0.1`.
