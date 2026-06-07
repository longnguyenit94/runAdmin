# Antigravity Web Access Configurator
# This script enables web search, web reading, and sets a modern User Agent in gui_config.json

$configPath = Join-Path $env:USERPROFILE ".antigravity_tools\gui_config.json"

if (-not (Test-Path $configPath)) {
    Write-Error "Configuration file not found at $configPath"
    exit
}

Write-Host "Reading configuration from $configPath..." -ForegroundColor Cyan
$json = Get-Content $configPath -Raw | ConvertFrom-Json

# Update ZAI MCP settings
Write-Host "Enabling Web Search and Web Reader..." -ForegroundColor Green
$json.proxy.zai.mcp.web_search_enabled = $true
$json.proxy.zai.mcp.web_reader_enabled = $true

# Update User Agent
Write-Host "Setting modern User Agent string..." -ForegroundColor Green
$json.proxy.user_agent_override = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36"

# Save back to file
Write-Host "Saving changes..." -ForegroundColor Yellow
$json | ConvertTo-Json -Depth 20 | Set-Content $configPath

Write-Host "Successfully updated Antigravity configuration!" -ForegroundColor Green
Write-Host "Please restart Antigravity or your IDE for changes to take effect." -ForegroundColor White
