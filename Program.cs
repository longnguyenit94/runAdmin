using System;
using System.IO;
using System.Net;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;

namespace PowerShellServer
{
    class Program
    {
        private static HttpListener _listener;
        private static string _url;

        static async Task Main(string[] args)
        {
            bool isAdmin = IsAdministrator();
            int port = isAdmin ? 9000 : 9001;
            _url = isAdmin ? $"http://*:{port}/" : $"http://localhost:{port}/";

            if (!isAdmin)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("Warning: This application is not running as Administrator.");
                Console.WriteLine($"Running on User Port: {port}");
                Console.ResetColor();
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine("Running with Administrator privileges.");
                Console.WriteLine($"Running on Admin Port: {port}");
                Console.ResetColor();

                Console.WriteLine("Configuring firewall...");
                await ConfigureFirewall(port);
            }

            _listener = new HttpListener();
            _listener.Prefixes.Add(_url);
            _listener.Start();

            Console.WriteLine($"Listening for requests on {_url}");
            Console.WriteLine("Endpoints: POST /run, GET/POST/DELETE /file, GET /list, GET /exists");
            Console.WriteLine($"Example: curl -X POST http://localhost:{port}/run -d \"Get-Process\"");
            Console.WriteLine("Press Ctrl+C to stop.");

            while (true)
            {
                try
                {
                    var context = await _listener.GetContextAsync();
                    _ = Task.Run(() => HandleRequest(context));
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Listener error: {ex.Message}");
                }
            }
        }

        static async Task HandleRequest(HttpListenerContext context)
        {
            var request = context.Request;
            var response = context.Response;

            if (request.HttpMethod == "POST" && request.Url.AbsolutePath == "/run")
            {
                try
                {
                    string command;
                    using (var reader = new StreamReader(request.InputStream, request.ContentEncoding))
                    {
                        command = await reader.ReadToEndAsync();
                    }

                    if (string.IsNullOrWhiteSpace(command))
                    {
                        await SendResponse(response, "Error: Command cannot be empty.", HttpStatusCode.BadRequest);
                        return;
                    }

                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Executing: {command}");

                    // Check for stream query parameter or Accept header
                    bool isStream = request.QueryString["stream"] == "true" || request.Headers["Accept"] == "text/event-stream";
                    bool isSse = request.QueryString["format"] == "sse" || request.Headers["Accept"] == "text/event-stream";

                    if (isStream)
                    {
                        response.StatusCode = (int)HttpStatusCode.OK;
                        response.ContentType = isSse ? "text/event-stream" : "text/plain; charset=utf-8";
                        response.Headers.Add("Cache-Control", "no-cache");
                        response.SendChunked = true;

                        var writeSemaphore = new SemaphoreSlim(1, 1);

                        try
                        {
                            int exitCode = await CommandExecutor.ExecuteStreamAsync(
                                command,
                                async (stdoutChunk) =>
                                {
                                    await writeSemaphore.WaitAsync();
                                    try
                                    {
                                        if (isSse)
                                        {
                                            await WriteSSEEvent(response.OutputStream, "stdout", stdoutChunk);
                                        }
                                        else
                                        {
                                            await WritePlainTextChunk(response.OutputStream, stdoutChunk);
                                        }
                                    }
                                    finally
                                    {
                                        writeSemaphore.Release();
                                    }
                                },
                                async (stderrChunk) =>
                                {
                                    await writeSemaphore.WaitAsync();
                                    try
                                    {
                                        if (isSse)
                                        {
                                            await WriteSSEEvent(response.OutputStream, "stderr", stderrChunk);
                                        }
                                        else
                                        {
                                            await WritePlainTextChunk(response.OutputStream, stderrChunk);
                                        }
                                    }
                                    finally
                                    {
                                        writeSemaphore.Release();
                                    }
                                }
                            );

                            if (isSse)
                            {
                                await writeSemaphore.WaitAsync();
                                try
                                {
                                    await WriteSSEEvent(response.OutputStream, "exitcode", exitCode.ToString());
                                }
                                finally
                                {
                                    writeSemaphore.Release();
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            await writeSemaphore.WaitAsync();
                            try
                            {
                                if (isSse)
                                {
                                    await WriteSSEEvent(response.OutputStream, "error", ex.Message);
                                }
                                else
                                {
                                    await WritePlainTextChunk(response.OutputStream, $"\nException: {ex.Message}\n");
                                }
                            }
                            finally
                            {
                                writeSemaphore.Release();
                            }
                        }
                        finally
                        {
                            response.OutputStream.Close();
                            response.Close();
                        }
                    }
                    else
                    {
                        var (output, error, exitCode) = await CommandExecutor.ExecuteAsync(command);

                        var result = new StringBuilder();
                        if (!string.IsNullOrEmpty(output)) result.AppendLine(output);
                        if (!string.IsNullOrEmpty(error))
                        {
                            result.AppendLine("--- ERROR ---");
                            result.AppendLine(error);
                        }

                        await SendResponse(response, result.ToString(), exitCode == 0 ? HttpStatusCode.OK : HttpStatusCode.InternalServerError);
                    }
                }
                catch (Exception ex)
                {
                    try
                    {
                        await SendResponse(response, $"Exception: {ex.Message}", HttpStatusCode.InternalServerError);
                    }
                    catch
                    {
                        // Ignore if response is already closed/sent
                    }
                }
            }
            else if (request.Url.AbsolutePath == "/file")
            {
                string path = request.QueryString["path"];
                if (string.IsNullOrEmpty(path))
                {
                    await SendResponse(response, "Error: 'path' query parameter is required.", HttpStatusCode.BadRequest);
                    return;
                }

                try
                {
                    if (request.HttpMethod == "GET")
                    {
                        if (!File.Exists(path))
                        {
                            await SendResponse(response, $"Error: File not found: {path}", HttpStatusCode.NotFound);
                            return;
                        }

                        byte[] fileData = await File.ReadAllBytesAsync(path);
                        response.ContentType = "application/octet-stream";
                        response.ContentLength64 = fileData.Length;
                        response.StatusCode = (int)HttpStatusCode.OK;
                        await response.OutputStream.WriteAsync(fileData, 0, fileData.Length);
                        response.Close();
                        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Downloaded: {path}");
                    }
                    else if (request.HttpMethod == "POST")
                    {
                        var directory = Path.GetDirectoryName(path);
                        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                        {
                            Directory.CreateDirectory(directory);
                        }

                        using (var fileStream = File.Create(path))
                        {
                            await request.InputStream.CopyToAsync(fileStream);
                        }
                        await SendResponse(response, $"Successfully uploaded to {path}", HttpStatusCode.OK);
                        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Uploaded: {path}");
                    }
                    else if (request.HttpMethod == "DELETE")
                    {
                        if (File.Exists(path))
                        {
                            File.Delete(path);
                            await SendResponse(response, $"Deleted file: {path}", HttpStatusCode.OK);
                        }
                        else if (Directory.Exists(path))
                        {
                            Directory.Delete(path, true);
                            await SendResponse(response, $"Deleted directory: {path}", HttpStatusCode.OK);
                        }
                        else
                        {
                            await SendResponse(response, $"Path not found: {path}", HttpStatusCode.NotFound);
                        }
                        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Deleted: {path}");
                    }
                    else
                    {
                        await SendResponse(response, "Method not allowed for /file. Use GET, POST, or DELETE.", HttpStatusCode.MethodNotAllowed);
                    }
                }
                catch (Exception ex)
                {
                    await SendResponse(response, $"File operation error: {ex.Message}", HttpStatusCode.InternalServerError);
                }
            }
            else if (request.Url.AbsolutePath == "/list")
            {
                string path = request.QueryString["path"] ?? Directory.GetCurrentDirectory();
                try
                {
                    if (!Directory.Exists(path))
                    {
                        await SendResponse(response, $"Error: Directory not found: {path}", HttpStatusCode.NotFound);
                        return;
                    }

                    var di = new DirectoryInfo(path);
                    var items = di.GetFileSystemInfos().Select(item => new
                    {
                        name = item.Name,
                        isDirectory = item is DirectoryInfo,
                        size = (item as FileInfo)?.Length ?? 0,
                        lastModified = item.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss")
                    });

                    string json = System.Text.Json.JsonSerializer.Serialize(items, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                    await SendResponse(response, json, HttpStatusCode.OK, "application/json");
                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Listed directory: {path}");
                }
                catch (Exception ex)
                {
                    await SendResponse(response, $"List error: {ex.Message}", HttpStatusCode.InternalServerError);
                }
            }
            else if (request.Url.AbsolutePath == "/exists")
            {
                string path = request.QueryString["path"];
                if (string.IsNullOrEmpty(path))
                {
                    await SendResponse(response, "Error: 'path' query parameter is required.", HttpStatusCode.BadRequest);
                    return;
                }

                bool exists = File.Exists(path) || Directory.Exists(path);
                await SendResponse(response, exists ? "Exists" : "Not Found", exists ? HttpStatusCode.OK : HttpStatusCode.NotFound);
            }
            else
            {
                await SendResponse(response, "Invalid endpoint. Use POST /run, GET/POST/DELETE /file, GET /list, or GET /exists", HttpStatusCode.NotFound);
            }
        }

        static async Task SendResponse(HttpListenerResponse response, string content, HttpStatusCode statusCode, string contentType = "text/plain; charset=utf-8")
        {
            byte[] buffer = Encoding.UTF8.GetBytes(content);
            response.StatusCode = (int)statusCode;
            response.ContentLength64 = buffer.Length;
            response.ContentType = contentType;

            try
            {
                await response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
            }
            finally
            {
                response.Close();
            }
        }

        static async Task ConfigureFirewall(int port)
        {
            try
            {
                string ruleName = $"PowerShellServer_{port}";
                // Remove existing rule to avoid duplicates
                await CommandExecutor.ExecuteAsync($"netsh advfirewall firewall delete rule name=\"{ruleName}\"", "cmd");
                // Add new rule
                var (output, error, exitCode) = await CommandExecutor.ExecuteAsync($"netsh advfirewall firewall add rule name=\"{ruleName}\" dir=in action=allow protocol=TCP localport={port}", "cmd");

                if (exitCode == 0)
                {
                    Console.WriteLine($"Successfully opened port {port} in Windows Firewall.");
                }
                else
                {
                    Console.WriteLine($"Firewall configuration warning: {error}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to configure firewall: {ex.Message}");
            }
        }

        static bool IsAdministrator()
        {
            using (var identity = WindowsIdentity.GetCurrent())
            {
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        static async Task WriteSSEEvent(Stream stream, string eventName, string data)
        {
            var sb = new StringBuilder();
            sb.Append($"event: {eventName}\n");

            using (var reader = new StringReader(data))
            {
                string? line;
                while ((line = await reader.ReadLineAsync()) != null)
                {
                    sb.Append($"data: {line}\n");
                }
            }
            sb.Append("\n");

            byte[] bytes = Encoding.UTF8.GetBytes(sb.ToString());
            await stream.WriteAsync(bytes, 0, bytes.Length);
            await stream.FlushAsync();
        }

        static async Task WritePlainTextChunk(Stream stream, string data)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(data);
            await stream.WriteAsync(bytes, 0, bytes.Length);
            await stream.FlushAsync();
        }
    }
}
