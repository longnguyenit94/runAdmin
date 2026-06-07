using System;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;

namespace PowerShellServer
{
    public class CommandExecutor
    {
        public static async Task<(string Output, string Error, int ExitCode)> ExecuteAsync(string command, string shell = "powershell")
        {
            // Support explicit shell selection via prefix
            if (command.StartsWith("cmd:")) {
                shell = "cmd";
                command = command.Substring(4).Trim();
            } else if (command.StartsWith("ps:")) {
                shell = "powershell";
                command = command.Substring(3).Trim();
            }

            var fileName = shell.ToLower() == "cmd" ? "cmd.exe" : "powershell.exe";
            var arguments = shell.ToLower() == "cmd" ? $"/c {command}" : $"-NoProfile -NonInteractive -Command \"{command}\"";

            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            using (var process = new Process { StartInfo = startInfo })
            {
                var outputBuilder = new StringBuilder();
                var errorBuilder = new StringBuilder();

                process.OutputDataReceived += (s, e) => { if (e.Data != null) outputBuilder.AppendLine(e.Data); };
                process.ErrorDataReceived += (s, e) => { if (e.Data != null) errorBuilder.AppendLine(e.Data); };

                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                await process.WaitForExitAsync();

                return (outputBuilder.ToString(), errorBuilder.ToString(), process.ExitCode);
            }
        }

        public static async Task<int> ExecuteStreamAsync(
            string command, 
            Func<string, Task> onOutput, 
            Func<string, Task> onError, 
            string shell = "powershell")
        {
            if (command.StartsWith("cmd:")) {
                shell = "cmd";
                command = command.Substring(4).Trim();
            } else if (command.StartsWith("ps:")) {
                shell = "powershell";
                command = command.Substring(3).Trim();
            }

            var fileName = shell.ToLower() == "cmd" ? "cmd.exe" : "powershell.exe";
            var arguments = shell.ToLower() == "cmd" ? $"/c {command}" : $"-NoProfile -NonInteractive -Command \"{command}\"";

            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            using (var process = new Process { StartInfo = startInfo })
            {
                process.Start();

                var outputTask = Task.Run(async () =>
                {
                    var buffer = new char[1024];
                    int bytesRead;
                    while ((bytesRead = await process.StandardOutput.ReadAsync(buffer, 0, buffer.Length)) > 0)
                    {
                        var text = new string(buffer, 0, bytesRead);
                        await onOutput(text);
                    }
                });

                var errorTask = Task.Run(async () =>
                {
                    var buffer = new char[1024];
                    int bytesRead;
                    while ((bytesRead = await process.StandardError.ReadAsync(buffer, 0, buffer.Length)) > 0)
                    {
                        var text = new string(buffer, 0, bytesRead);
                        await onError(text);
                    }
                });

                await Task.WhenAll(outputTask, errorTask);
                await process.WaitForExitAsync();

                return process.ExitCode;
            }
        }
    }
}
