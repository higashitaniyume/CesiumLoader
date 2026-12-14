using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace AstralParty.Toys.MCP.Mod.Mcp
{
    /// <summary>收到的本地 HTTP 请求。</summary>
    internal sealed class LocalHttpRequest
    {
        public string Method;
        public string RawTarget;
        public string Path;
        public string Query;
        public string HttpVersion;
        public Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string Body = string.Empty;
        public bool KeepAlive;

        public string GetHeader(string name)
        {
            string val;
            return Headers.TryGetValue(name, out val) ? val : null;
        }
    }

    /// <summary>待发出的本地 HTTP 响应。</summary>
    internal sealed class LocalHttpResponse
    {
        public int StatusCode = 200;
        public string ReasonPhrase = "OK";
        public string ContentType = "application/json; charset=utf-8";
        public string Body = string.Empty;
        public Dictionary<string, string> ExtraHeaders;
        public bool ForceClose;

        public static LocalHttpResponse Json(int statusCode, string reason, string json, Dictionary<string, string> extraHeaders = null)
        {
            return new LocalHttpResponse
            {
                StatusCode = statusCode,
                ReasonPhrase = reason,
                ContentType = "application/json; charset=utf-8",
                Body = json ?? string.Empty,
                ExtraHeaders = extraHeaders
            };
        }

        public static LocalHttpResponse Empty(int statusCode, string reason, Dictionary<string, string> extraHeaders = null)
        {
            return new LocalHttpResponse
            {
                StatusCode = statusCode,
                ReasonPhrase = reason,
                ContentType = null,
                Body = string.Empty,
                ExtraHeaders = extraHeaders
            };
        }
    }

    /// <summary>
    /// 延迟完成的 HTTP 响应（供 <c>aptmcp_pending(waitMs)</c> 事件驱动长轮询使用，零后台线程）。
    /// </summary>
    internal sealed class DeferredHttpAction
    {
        public long DeadlineMs;
        /// <summary>每帧调用一次；返回 true 表示条件已满足或已超时，并产出最终响应。</summary>
        public Func<long, LocalHttpResponse> TryComplete;
    }

    /// <summary>路由处理结果：立即响应或挂起等待条件触发。</summary>
    internal sealed class HttpHandleResult
    {
        public LocalHttpResponse Immediate;
        public DeferredHttpAction Deferred;

        public static HttpHandleResult FromResponse(LocalHttpResponse response)
        {
            return new HttpHandleResult { Immediate = response };
        }

        public static HttpHandleResult FromDeferred(long deadlineMs, Func<long, LocalHttpResponse> tryComplete)
        {
            return new HttpHandleResult
            {
                Deferred = new DeferredHttpAction
                {
                    DeadlineMs = deadlineMs,
                    TryComplete = tryComplete
                }
            };
        }
    }

    /// <summary>
    /// 面向 HybridCLR / IL2CPP 热更环境的零依赖、非阻塞本机回环 HTTP/1.1 服务端。
    ///
    /// 设计要点：
    ///   - 仅使用游戏 AOT <c>System.dll</c> 完整保留的 <see cref="Socket"/> TCP 接口（不触碰被裁剪的
    ///     <c>HttpListener</c> / <c>TcpListener</c> / <c>FileStream</c>）；
    ///   - 零后台线程，由主线程 <see cref="Tick"/> 驱动（彻底避免 <c>il2cpp_shutdown()</c> 等待后台线程卡死退出）；
    ///   - 仅绑定 <c>127.0.0.1</c>，强制校验 <c>Host</c> 与 <c>Origin</c>（防 DNS Rebinding / 跨站 CSRF），可选 Bearer Token；
    ///   - 完整支持 <c>Content-Length</c>、<c>Transfer-Encoding: chunked</c>、<c>Expect: 100-continue</c> 与 Keep-Alive；
    ///   - 支持延迟挂起响应，让长轮询在条件变化当帧立即返回。
    /// </summary>
    internal sealed class LocalHttpServer
    {
        public const int DefaultPort = 24810;
        private const int MaxPortProbeSpan = 16;
        private const int MaxConnections = 16;
        private const int MaxHeaderBytes = 16 * 1024;
        private const int MaxBodyBytes = 256 * 1024;
        private const int IdleTimeoutMs = 15000;
        private const int ReadTimeoutMs = 10000;
        private const int WriteTimeoutMs = 10000;

        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        private readonly Func<LocalHttpRequest, long, HttpHandleResult> _handler;
        private readonly List<ClientConn> _connections = new List<ClientConn>(8);
        private readonly byte[] _scratch = new byte[8192];

        private Socket _listener;
        private string _authToken;
        private bool _running;

        public int BoundPort { get; private set; }
        public bool IsRunning { get { return _running && _listener != null; } }
        public string BaseUrl { get { return BoundPort > 0 ? "http://127.0.0.1:" + BoundPort : null; } }
        public string McpUrl { get { return BoundPort > 0 ? "http://127.0.0.1:" + BoundPort + "/mcp" : null; } }
        public string HealthUrl { get { return BoundPort > 0 ? "http://127.0.0.1:" + BoundPort + "/health" : null; } }
        public int ActiveConnections { get { return _connections.Count; } }

        public LocalHttpServer(Func<LocalHttpRequest, long, HttpHandleResult> handler, string authToken = null)
        {
            if (handler == null) throw new ArgumentNullException("handler");
            _handler = handler;
            _authToken = string.IsNullOrEmpty(authToken) ? null : authToken.Trim();
        }

        public void SetAuthToken(string token)
        {
            _authToken = string.IsNullOrEmpty(token) ? null : token.Trim();
        }

        /// <summary>
        /// 尝试在 <c>127.0.0.1</c> 启动监听。若 <paramref name="preferredPort"/> 被占用，
        /// 自动顺延探测后续端口（多开场景），最后退回系统临时端口 0。
        /// </summary>
        public bool Start(int preferredPort, out string error)
        {
            error = null;
            Stop();

            int startPort = preferredPort < 0 || preferredPort > 65535 ? DefaultPort : preferredPort;

            if (startPort == 0)
            {
                if (TryBindPort(0, out error)) return true;
                return false;
            }

            string lastError = null;
            int maxPort = Math.Min(65535, startPort + MaxPortProbeSpan - 1);
            for (int port = startPort; port <= maxPort; port++)
            {
                if (TryBindPort(port, out lastError)) return true;
            }

            if (TryBindPort(0, out lastError)) return true;

            error = lastError ?? "无法在 127.0.0.1 绑定监听端口";
            return false;
        }

        private bool TryBindPort(int port, out string error)
        {
            error = null;
            Socket sock = null;
            try
            {
                sock = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                try { sock.ExclusiveAddressUse = true; } catch { }
                sock.Bind(new IPEndPoint(IPAddress.Loopback, port));
                sock.Listen(16);
                sock.Blocking = false;

                var ep = sock.LocalEndPoint as IPEndPoint;
                BoundPort = ep != null ? ep.Port : port;
                _listener = sock;
                _running = true;
                return true;
            }
            catch (Exception e)
            {
                error = e.GetType().Name + ": " + e.Message;
                try { if (sock != null) sock.Close(); } catch { }
                return false;
            }
        }

        /// <summary>停止监听并关闭所有活跃连接。</summary>
        public void Stop()
        {
            _running = false;
            for (int i = 0; i < _connections.Count; i++)
            {
                _connections[i].Close();
            }
            _connections.Clear();

            if (_listener != null)
            {
                try { _listener.Close(); } catch { }
                _listener = null;
            }
            BoundPort = 0;
        }

        /// <summary>
        /// 每帧驱动：非阻塞接收新连接、读取请求、推进挂起长轮询与写出响应。
        /// 不会阻塞调用线程。
        /// </summary>
        public void Tick(long nowMs)
        {
            if (!_running || _listener == null) return;

            AcceptPending(nowMs);

            for (int i = _connections.Count - 1; i >= 0; i--)
            {
                var conn = _connections[i];
                try
                {
                    ProcessConnection(conn, nowMs);
                }
                catch
                {
                    conn.Close();
                }

                if (conn.Closed)
                {
                    _connections.RemoveAt(i);
                }
            }
        }

        private void AcceptPending(long nowMs)
        {
            for (int i = 0; i < 8; i++)
            {
                bool readable;
                try { readable = _listener.Poll(0, SelectMode.SelectRead); }
                catch { return; }
                if (!readable) break;

                Socket client;
                try { client = _listener.Accept(); }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.WouldBlock) { break; }
                catch { break; }

                if (client == null) break;

                try
                {
                    // 仅接受本机回环对端
                    var remote = client.RemoteEndPoint as IPEndPoint;
                    if (remote != null && !IPAddress.IsLoopback(remote.Address))
                    {
                        client.Close();
                        continue;
                    }

                    if (_connections.Count >= MaxConnections)
                    {
                        client.Close();
                        continue;
                    }

                    client.Blocking = false;
                    try { client.NoDelay = true; } catch { }
                    _connections.Add(new ClientConn(client, nowMs));
                }
                catch
                {
                    try { client.Close(); } catch { }
                }
            }
        }

        private void ProcessConnection(ClientConn conn, long nowMs)
        {
            if (conn.State == ConnState.Writing)
            {
                FlushWrite(conn, nowMs);
                return;
            }

            if (conn.State == ConnState.Deferred)
            {
                // 检测客户端是否已主动断开（如取消长轮询）
                if (IsPeerDisconnected(conn.Socket))
                {
                    conn.Close();
                    return;
                }

                LocalHttpResponse ready = null;
                try { ready = conn.Deferred.TryComplete(nowMs); }
                catch
                {
                    ready = LocalHttpResponse.Json(500, "Internal Server Error",
                        "{\"error\":\"deferred handler exception\"}");
                }

                if (ready != null)
                {
                    BeginWrite(conn, ready, conn.CurrentRequest, nowMs);
                    FlushWrite(conn, nowMs);
                }
                else if (nowMs > conn.Deferred.DeadlineMs + 5000)
                {
                    // 防御性兜底，避免挂起回调异常导致连接永久泄露
                    BeginWrite(conn, LocalHttpResponse.Json(504, "Gateway Timeout",
                        "{\"error\":\"deferred response timeout\"}"), conn.CurrentRequest, nowMs);
                    FlushWrite(conn, nowMs);
                }
                return;
            }

            // ReadingHeaders / ReadingBody
            ReadAvailable(conn, nowMs);
            if (conn.Closed) return;

            if (conn.State == ConnState.ReadingHeaders)
            {
                if (!TryParseHeaders(conn, nowMs))
                {
                    if (!conn.Closed)
                    {
                        int limit = conn.RecvCount == 0 ? IdleTimeoutMs : ReadTimeoutMs;
                        if (nowMs - conn.LastActivityMs > limit) conn.Close();
                    }
                    return;
                }
            }

            if (conn.State == ConnState.ReadingBody)
            {
                if (!TryExtractBody(conn, nowMs))
                {
                    if (!conn.Closed && nowMs - conn.LastActivityMs > ReadTimeoutMs)
                    {
                        BeginWriteError(conn, 408, "Request Timeout", "请求体读取超时", nowMs);
                        FlushWrite(conn, nowMs);
                    }
                    return;
                }
            }

            if (conn.State == ConnState.ReadyToDispatch)
            {
                DispatchRequest(conn, nowMs);
            }
        }

        private void ReadAvailable(ClientConn conn, long nowMs)
        {
            for (int iter = 0; iter < 8; iter++)
            {
                int avail;
                try { avail = conn.Socket.Available; }
                catch { conn.Close(); return; }

                if (avail <= 0)
                {
                    // 若可读但 Available == 0，检测是否对端优雅关闭 FIN
                    bool readable;
                    try { readable = conn.Socket.Poll(0, SelectMode.SelectRead); }
                    catch { conn.Close(); return; }
                    if (!readable) break;
                }

                int n;
                try
                {
                    n = conn.Socket.Receive(_scratch, 0, _scratch.Length, SocketFlags.None);
                }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.WouldBlock)
                {
                    break;
                }
                catch
                {
                    conn.Close();
                    return;
                }

                if (n <= 0)
                {
                    conn.Close();
                    return;
                }

                conn.LastActivityMs = nowMs;
                if (conn.RecvCount + n > MaxHeaderBytes + MaxBodyBytes + 4096)
                {
                    BeginWriteError(conn, 413, "Payload Too Large", "请求超出大小限制", nowMs);
                    FlushWrite(conn, nowMs);
                    return;
                }
                conn.AppendRecv(_scratch, n);
            }
        }

        private bool TryParseHeaders(ClientConn conn, long nowMs)
        {
            int headerEnd = FindHeaderEnd(conn.RecvBuf, conn.RecvCount);
            if (headerEnd < 0)
            {
                if (conn.RecvCount > MaxHeaderBytes)
                {
                    BeginWriteError(conn, 431, "Request Header Fields Too Large", "请求头超过 16 KB 上限", nowMs);
                    FlushWrite(conn, nowMs);
                }
                return false;
            }

            string headerText = Encoding.ASCII.GetString(conn.RecvBuf, 0, headerEnd);
            string[] lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0 || string.IsNullOrEmpty(lines[0]))
            {
                BeginWriteError(conn, 400, "Bad Request", "空的 HTTP 请求行", nowMs);
                FlushWrite(conn, nowMs);
                return false;
            }

            string[] reqLine = lines[0].Split(' ');
            if (reqLine.Length < 3)
            {
                BeginWriteError(conn, 400, "Bad Request", "非法 HTTP 请求行", nowMs);
                FlushWrite(conn, nowMs);
                return false;
            }

            var req = new LocalHttpRequest
            {
                Method = reqLine[0].Trim().ToUpperInvariant(),
                RawTarget = reqLine[1].Trim(),
                HttpVersion = reqLine[2].Trim()
            };

            int qIdx = req.RawTarget.IndexOf('?');
            if (qIdx >= 0)
            {
                req.Path = req.RawTarget.Substring(0, qIdx);
                req.Query = req.RawTarget.Substring(qIdx + 1);
            }
            else
            {
                req.Path = req.RawTarget;
                req.Query = string.Empty;
            }

            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Length == 0) continue;
                int colon = line.IndexOf(':');
                if (colon <= 0) continue;
                string key = line.Substring(0, colon).Trim();
                string val = line.Substring(colon + 1).Trim();
                if (req.Headers.ContainsKey(key))
                    req.Headers[key] = req.Headers[key] + ", " + val;
                else
                    req.Headers[key] = val;
            }

            string connHdr = req.GetHeader("Connection");
            bool isHttp10 = string.Equals(req.HttpVersion, "HTTP/1.0", StringComparison.OrdinalIgnoreCase);
            if (isHttp10)
                req.KeepAlive = connHdr != null && connHdr.IndexOf("keep-alive", StringComparison.OrdinalIgnoreCase) >= 0;
            else
                req.KeepAlive = connHdr == null || connHdr.IndexOf("close", StringComparison.OrdinalIgnoreCase) < 0;

            conn.CurrentRequest = req;
            conn.ConsumeRecv(headerEnd + 4);

            string te = req.GetHeader("Transfer-Encoding");
            bool chunked = te != null && te.IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0;
            conn.IsChunked = chunked;

            if (!chunked)
            {
                string cl = req.GetHeader("Content-Length");
                if (!string.IsNullOrEmpty(cl))
                {
                    int len;
                    if (!int.TryParse(cl.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out len) || len < 0)
                    {
                        BeginWriteError(conn, 400, "Bad Request", "非法 Content-Length", nowMs);
                        FlushWrite(conn, nowMs);
                        return false;
                    }
                    if (len > MaxBodyBytes)
                    {
                        BeginWriteError(conn, 413, "Payload Too Large", "请求体超过 256 KB 上限", nowMs);
                        FlushWrite(conn, nowMs);
                        return false;
                    }
                    conn.ExpectedBodyLength = len;
                }
                else
                {
                    conn.ExpectedBodyLength = 0;
                }
            }

            // 支持 Expect: 100-continue（.NET HttpClient 较大请求体可能发送）
            string expect = req.GetHeader("Expect");
            if (expect != null && expect.IndexOf("100-continue", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                try
                {
                    byte[] cont = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                    conn.Socket.Send(cont);
                }
                catch { }
            }

            conn.State = (conn.IsChunked || conn.ExpectedBodyLength > 0)
                ? ConnState.ReadingBody
                : ConnState.ReadyToDispatch;
            return true;
        }

        private bool TryExtractBody(ClientConn conn, long nowMs)
        {
            if (!conn.IsChunked)
            {
                if (conn.RecvCount < conn.ExpectedBodyLength) return false;
                conn.CurrentRequest.Body = conn.ExpectedBodyLength == 0
                    ? string.Empty
                    : Utf8NoBom.GetString(conn.RecvBuf, 0, conn.ExpectedBodyLength);
                conn.ConsumeRecv(conn.ExpectedBodyLength);
                conn.State = ConnState.ReadyToDispatch;
                return true;
            }

            byte[] decoded;
            int consumed;
            int status = TryDecodeChunked(conn.RecvBuf, conn.RecvCount, MaxBodyBytes, out decoded, out consumed);
            if (status == 0) return false; // 还需要更多数据
            if (status < 0)
            {
                int code = status == -2 ? 413 : 400;
                string reason = status == -2 ? "Payload Too Large" : "Bad Request";
                BeginWriteError(conn, code, reason, status == -2 ? "分块请求体超出上限" : "非法分块传输编码", nowMs);
                FlushWrite(conn, nowMs);
                return false;
            }

            conn.CurrentRequest.Body = decoded.Length == 0 ? string.Empty : Utf8NoBom.GetString(decoded, 0, decoded.Length);
            conn.ConsumeRecv(consumed);
            conn.State = ConnState.ReadyToDispatch;
            return true;
        }

        private void DispatchRequest(ClientConn conn, long nowMs)
        {
            var req = conn.CurrentRequest;

            // 1. Host 校验（防 DNS Rebinding）
            string host = req.GetHeader("Host");
            if (!IsAllowedHost(host))
            {
                BeginWriteError(conn, 403, "Forbidden", "拒绝非本机 Host 头: " + (host ?? "<missing>"), nowMs);
                FlushWrite(conn, nowMs);
                return;
            }

            // 2. Origin 校验（防跨站网页调用本机 MCP）
            string origin = req.GetHeader("Origin");
            if (!string.IsNullOrEmpty(origin) && !IsAllowedLoopbackOrigin(origin))
            {
                BeginWriteError(conn, 403, "Forbidden", "拒绝非本机 Origin 头: " + origin, nowMs);
                FlushWrite(conn, nowMs);
                return;
            }

            // 3. 可选 Bearer Token 校验（OPTIONS 预检放行）
            if (!string.IsNullOrEmpty(_authToken) && !string.Equals(req.Method, "OPTIONS", StringComparison.Ordinal))
            {
                string auth = req.GetHeader("Authorization");
                if (!VerifyBearerToken(auth, _authToken))
                {
                    var hdrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        { "WWW-Authenticate", "Bearer realm=\"astralparty-mcp\"" }
                    };
                    BeginWrite(conn, LocalHttpResponse.Json(401, "Unauthorized",
                        "{\"error\":\"missing or invalid Bearer token\"}", hdrs), req, nowMs);
                    FlushWrite(conn, nowMs);
                    return;
                }
            }

            HttpHandleResult result;
            try
            {
                result = _handler(req, nowMs);
            }
            catch (Exception e)
            {
                result = HttpHandleResult.FromResponse(LocalHttpResponse.Json(500, "Internal Server Error",
                    "{\"error\":\"unhandled server error\",\"detail\":\"" + EscapeJson(e.Message) + "\"}"));
            }

            if (result != null && result.Deferred != null)
            {
                conn.Deferred = result.Deferred;
                conn.State = ConnState.Deferred;
                conn.LastActivityMs = nowMs;
                return;
            }

            var resp = result != null && result.Immediate != null
                ? result.Immediate
                : LocalHttpResponse.Empty(204, "No Content");

            BeginWrite(conn, resp, req, nowMs);
            FlushWrite(conn, nowMs);
        }

        private void BeginWriteError(ClientConn conn, int statusCode, string reason, string message, long nowMs)
        {
            var resp = LocalHttpResponse.Json(statusCode, reason,
                "{\"error\":\"" + EscapeJson(message) + "\"}");
            resp.ForceClose = true;
            BeginWrite(conn, resp, conn.CurrentRequest, nowMs);
        }

        private void BeginWrite(ClientConn conn, LocalHttpResponse resp, LocalHttpRequest req, long nowMs)
        {
            byte[] bodyBytes = string.IsNullOrEmpty(resp.Body) ? new byte[0] : Utf8NoBom.GetBytes(resp.Body);
            bool keepAlive = req != null && req.KeepAlive && !resp.ForceClose;

            var sb = new StringBuilder(256);
            sb.Append("HTTP/1.1 ").Append(resp.StatusCode).Append(' ').Append(resp.ReasonPhrase ?? "OK").Append("\r\n");
            if (!string.IsNullOrEmpty(resp.ContentType))
                sb.Append("Content-Type: ").Append(resp.ContentType).Append("\r\n");
            sb.Append("Content-Length: ").Append(bodyBytes.Length.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            sb.Append("Cache-Control: no-store\r\n");
            sb.Append("Connection: ").Append(keepAlive ? "keep-alive" : "close").Append("\r\n");

            // 若客户端带了合法本机 Origin，回传 CORS 头便于本地调试工具
            string origin = req != null ? req.GetHeader("Origin") : null;
            if (!string.IsNullOrEmpty(origin) && IsAllowedLoopbackOrigin(origin))
            {
                sb.Append("Access-Control-Allow-Origin: ").Append(origin).Append("\r\n");
                sb.Append("Access-Control-Allow-Headers: Content-Type, Accept, Authorization, Mcp-Session-Id, MCP-Protocol-Version, Last-Event-ID\r\n");
                sb.Append("Access-Control-Expose-Headers: Mcp-Session-Id, MCP-Protocol-Version\r\n");
                sb.Append("Access-Control-Allow-Methods: GET, POST, DELETE, OPTIONS\r\n");
            }

            if (resp.ExtraHeaders != null)
            {
                foreach (var kv in resp.ExtraHeaders)
                {
                    if (string.IsNullOrEmpty(kv.Key) || kv.Value == null) continue;
                    sb.Append(kv.Key).Append(": ").Append(kv.Value).Append("\r\n");
                }
            }
            sb.Append("\r\n");

            byte[] headerBytes = Encoding.ASCII.GetBytes(sb.ToString());
            byte[] packet = new byte[headerBytes.Length + bodyBytes.Length];
            Buffer.BlockCopy(headerBytes, 0, packet, 0, headerBytes.Length);
            if (bodyBytes.Length > 0)
                Buffer.BlockCopy(bodyBytes, 0, packet, headerBytes.Length, bodyBytes.Length);

            conn.SendBuf = packet;
            conn.SendOffset = 0;
            conn.KeepAliveAfterWrite = keepAlive;
            conn.Deferred = null;
            conn.State = ConnState.Writing;
            conn.LastActivityMs = nowMs;
        }

        private void FlushWrite(ClientConn conn, long nowMs)
        {
            while (conn.SendBuf != null && conn.SendOffset < conn.SendBuf.Length)
            {
                int sent;
                try
                {
                    sent = conn.Socket.Send(conn.SendBuf, conn.SendOffset, conn.SendBuf.Length - conn.SendOffset, SocketFlags.None);
                }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.WouldBlock)
                {
                    if (nowMs - conn.LastActivityMs > WriteTimeoutMs) conn.Close();
                    return;
                }
                catch
                {
                    conn.Close();
                    return;
                }

                if (sent <= 0)
                {
                    conn.Close();
                    return;
                }

                conn.SendOffset += sent;
                conn.LastActivityMs = nowMs;
            }

            conn.SendBuf = null;
            conn.SendOffset = 0;

            if (conn.KeepAliveAfterWrite)
            {
                conn.ResetForNextRequest(nowMs);
            }
            else
            {
                conn.Close();
            }
        }

        // ============================== 辅助校验与编解码 ==============================

        internal static bool IsAllowedHost(string hostHeader)
        {
            if (string.IsNullOrEmpty(hostHeader)) return true; // HTTP/1.0 容忍无 Host；HTTP/1.1 正常总有 Host
            string h = hostHeader.Trim();
            if (h.StartsWith("[", StringComparison.Ordinal))
            {
                int endBracket = h.IndexOf(']');
                if (endBracket <= 0) return false;
                string ipv6 = h.Substring(1, endBracket - 1);
                return string.Equals(ipv6, "::1", StringComparison.Ordinal);
            }

            int colon = h.IndexOf(':');
            string hostOnly = colon >= 0 ? h.Substring(0, colon) : h;
            return string.Equals(hostOnly, "127.0.0.1", StringComparison.Ordinal)
                || string.Equals(hostOnly, "localhost", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsAllowedLoopbackOrigin(string origin)
        {
            if (string.IsNullOrEmpty(origin)) return true;
            string o = origin.Trim();
            if (string.Equals(o, "null", StringComparison.OrdinalIgnoreCase)) return false;

            string rest = null;
            if (o.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) rest = o.Substring(7);
            else if (o.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) rest = o.Substring(8);
            else return false;

            int slash = rest.IndexOf('/');
            if (slash >= 0) rest = rest.Substring(0, slash);
            return IsAllowedHost(rest);
        }

        internal static bool VerifyBearerToken(string authHeader, string expectedToken)
        {
            if (string.IsNullOrEmpty(expectedToken)) return true;
            if (string.IsNullOrEmpty(authHeader)) return false;
            const string prefix = "Bearer ";
            if (!authHeader.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
            string given = authHeader.Substring(prefix.Length).Trim();
            if (given.Length != expectedToken.Length) return false;
            int diff = 0;
            for (int i = 0; i < given.Length; i++) diff |= given[i] ^ expectedToken[i];
            return diff == 0;
        }

        private static bool IsPeerDisconnected(Socket sock)
        {
            try
            {
                return sock.Poll(0, SelectMode.SelectRead) && sock.Available == 0;
            }
            catch
            {
                return true;
            }
        }

        private static int FindHeaderEnd(byte[] buf, int count)
        {
            for (int i = 0; i <= count - 4; i++)
            {
                if (buf[i] == '\r' && buf[i + 1] == '\n' && buf[i + 2] == '\r' && buf[i + 3] == '\n')
                    return i;
            }
            return -1;
        }

        /// <summary>
        /// 解码 HTTP/1.1 chunked 传输体。
        /// 返回：1 = 成功完成，0 = 数据未齐需继续读，-1 = 格式错误，-2 = 超出大小上限。
        /// </summary>
        internal static int TryDecodeChunked(byte[] buf, int count, int maxBytes, out byte[] decoded, out int consumed)
        {
            decoded = null;
            consumed = 0;
            var chunks = new List<byte[]>();
            int total = 0;
            int pos = 0;

            while (true)
            {
                int lineEnd = FindCrlf(buf, pos, count);
                if (lineEnd < 0) return 0;

                string sizeLine = Encoding.ASCII.GetString(buf, pos, lineEnd - pos).Trim();
                int semi = sizeLine.IndexOf(';');
                if (semi >= 0) sizeLine = sizeLine.Substring(0, semi).Trim();

                int chunkLen;
                if (sizeLine.Length == 0 || !int.TryParse(sizeLine, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out chunkLen) || chunkLen < 0)
                    return -1;

                pos = lineEnd + 2;
                if (chunkLen == 0)
                {
                    // 跳过可选 trailer 头，直到空行 \r\n
                    while (true)
                    {
                        int trailerEnd = FindCrlf(buf, pos, count);
                        if (trailerEnd < 0) return 0;
                        if (trailerEnd == pos)
                        {
                            consumed = trailerEnd + 2;
                            decoded = ConcatBytes(chunks, total);
                            return 1;
                        }
                        pos = trailerEnd + 2;
                    }
                }

                if (total + chunkLen > maxBytes) return -2;
                if (pos + chunkLen + 2 > count) return 0;
                if (buf[pos + chunkLen] != '\r' || buf[pos + chunkLen + 1] != '\n') return -1;

                byte[] slice = new byte[chunkLen];
                Buffer.BlockCopy(buf, pos, slice, 0, chunkLen);
                chunks.Add(slice);
                total += chunkLen;
                pos += chunkLen + 2;
            }
        }

        private static int FindCrlf(byte[] buf, int start, int count)
        {
            for (int i = start; i <= count - 2; i++)
            {
                if (buf[i] == '\r' && buf[i + 1] == '\n') return i;
            }
            return -1;
        }

        private static byte[] ConcatBytes(List<byte[]> chunks, int total)
        {
            byte[] result = new byte[total];
            int offset = 0;
            for (int i = 0; i < chunks.Count; i++)
            {
                byte[] c = chunks[i];
                Buffer.BlockCopy(c, 0, result, offset, c.Length);
                offset += c.Length;
            }
            return result;
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < ' ') sb.Append(' ');
                else sb.Append(c);
            }
            return sb.ToString();
        }

        // ============================== 连接状态机 ==============================

        private enum ConnState
        {
            ReadingHeaders,
            ReadingBody,
            ReadyToDispatch,
            Deferred,
            Writing
        }

        private sealed class ClientConn
        {
            public readonly Socket Socket;
            public ConnState State = ConnState.ReadingHeaders;
            public byte[] RecvBuf = new byte[4096];
            public int RecvCount;
            public LocalHttpRequest CurrentRequest;
            public bool IsChunked;
            public int ExpectedBodyLength;
            public DeferredHttpAction Deferred;
            public byte[] SendBuf;
            public int SendOffset;
            public bool KeepAliveAfterWrite;
            public long LastActivityMs;
            public bool Closed;

            public ClientConn(Socket socket, long nowMs)
            {
                Socket = socket;
                LastActivityMs = nowMs;
            }

            public void AppendRecv(byte[] src, int len)
            {
                int need = RecvCount + len;
                if (need > RecvBuf.Length)
                {
                    int newSize = RecvBuf.Length;
                    while (newSize < need) newSize *= 2;
                    byte[] grown = new byte[newSize];
                    if (RecvCount > 0) Buffer.BlockCopy(RecvBuf, 0, grown, 0, RecvCount);
                    RecvBuf = grown;
                }
                Buffer.BlockCopy(src, 0, RecvBuf, RecvCount, len);
                RecvCount = need;
            }

            public void ConsumeRecv(int count)
            {
                if (count <= 0) return;
                if (count >= RecvCount)
                {
                    RecvCount = 0;
                    return;
                }
                int remain = RecvCount - count;
                Buffer.BlockCopy(RecvBuf, count, RecvBuf, 0, remain);
                RecvCount = remain;
            }

            public void ResetForNextRequest(long nowMs)
            {
                CurrentRequest = null;
                IsChunked = false;
                ExpectedBodyLength = 0;
                Deferred = null;
                State = ConnState.ReadingHeaders;
                LastActivityMs = nowMs;
            }

            public void Close()
            {
                if (Closed) return;
                Closed = true;
                Deferred = null;
                SendBuf = null;
                try { Socket.Shutdown(SocketShutdown.Both); } catch { }
                try { Socket.Close(); } catch { }
            }
        }
    }
}
