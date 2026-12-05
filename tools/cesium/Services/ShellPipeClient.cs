using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Apcsm.Services
{
    internal sealed class ShellPipeEndpoint
    {
        public string PipeName { get; init; }
        public int Pid { get; init; }
    }

    internal sealed class ShellPipeResponse
    {
        public bool Ok { get; init; }
        public int Pid { get; init; }
        public string Profile { get; init; } = "";
        public string Command { get; init; } = "";
        public List<string> Lines { get; init; } = new();
        public string Text { get; init; } = "";
        public string RawJson { get; init; } = "";
        public string Error { get; init; }
    }

    internal static class ShellPipeClient
    {
        public const string PipePrefix = "cesium-shell-";

        public static List<ShellPipeEndpoint> Discover()
        {
            var result = new List<ShellPipeEndpoint>();
            try
            {
                foreach (string full in Directory.GetFiles(@"\\.\pipe\", PipePrefix + "*"))
                {
                    string name = Path.GetFileName(full);
                    if (string.IsNullOrEmpty(name) || !name.StartsWith(PipePrefix, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (int.TryParse(name.Substring(PipePrefix.Length), out int pid))
                    {
                        result.Add(new ShellPipeEndpoint { PipeName = name, Pid = pid });
                    }
                }
            }
            catch { }
            result.Sort((a, b) => a.Pid.CompareTo(b.Pid));
            return result;
        }

        public static ShellPipeResponse Send(string pipeName, string command, int timeoutMs = 4000)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.None);
                client.Connect(timeoutMs);
                if (OperatingSystem.IsWindows())
                {
                    try { client.ReadMode = PipeTransmissionMode.Message; } catch { }
                }

                byte[] reqBytes = Encoding.UTF8.GetBytes(command ?? "");
                client.Write(reqBytes, 0, reqBytes.Length);
                client.Flush();

                using var ms = new MemoryStream();
                byte[] buf = new byte[4096];
                do
                {
                    int n = client.Read(buf, 0, buf.Length);
                    if (n <= 0) break;
                    ms.Write(buf, 0, n);
                }
                while (!client.IsMessageComplete);

                string raw = Encoding.UTF8.GetString(ms.ToArray());
                return ParseResponse(raw);
            }
            catch (TimeoutException)
            {
                return new ShellPipeResponse { Ok = false, Error = $"连接管道 {pipeName} 超时（{timeoutMs}ms）" };
            }
            catch (Exception ex)
            {
                return new ShellPipeResponse { Ok = false, Error = ex.Message };
            }
        }

        internal static ShellPipeResponse ParseResponse(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return new ShellPipeResponse { Ok = false, RawJson = raw ?? "", Error = "空响应" };

            try
            {
                using var doc = JsonDocument.Parse(raw);
                var root = doc.RootElement;
                var lines = new List<string>();
                if (root.TryGetProperty("lines", out var linesElem) && linesElem.ValueKind == JsonValueKind.Array)
                {
                    foreach (var l in linesElem.EnumerateArray())
                        if (l.ValueKind == JsonValueKind.String) lines.Add(l.GetString() ?? "");
                }

                string text = root.TryGetProperty("text", out var tElem) && tElem.ValueKind == JsonValueKind.String
                    ? tElem.GetString()
                    : string.Join(Environment.NewLine, lines);

                return new ShellPipeResponse
                {
                    Ok = root.TryGetProperty("ok", out var okElem) && okElem.ValueKind == JsonValueKind.True,
                    Pid = root.TryGetProperty("pid", out var pidElem) && pidElem.ValueKind == JsonValueKind.Number ? pidElem.GetInt32() : 0,
                    Profile = root.TryGetProperty("profile", out var pElem) && pElem.ValueKind == JsonValueKind.String ? pElem.GetString() : "",
                    Command = root.TryGetProperty("command", out var cElem) && cElem.ValueKind == JsonValueKind.String ? cElem.GetString() : "",
                    Lines = lines,
                    Text = text ?? "",
                    RawJson = raw,
                    Error = root.TryGetProperty("error", out var eElem) && eElem.ValueKind == JsonValueKind.String ? eElem.GetString() : null
                };
            }
            catch
            {
                return new ShellPipeResponse { Ok = true, Text = raw, RawJson = raw, Lines = new List<string> { raw } };
            }
        }
    }
}
