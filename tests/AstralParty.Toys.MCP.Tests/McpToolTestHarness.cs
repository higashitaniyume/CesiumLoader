using System;
using System.Collections.Generic;
using System.IO.Pipelines;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace AstralParty.Toys.MCP.Tests
{
    internal sealed class TestToolDescriptor
    {
        public string Name { get; init; }
        public string Title { get; init; }
        public string Description { get; init; }
        public JsonElement InputSchema { get; init; }
        public bool ReadOnly { get; init; }
        public bool Destructive { get; init; }
    }

    internal sealed class TestToolCallResult
    {
        public bool IsError { get; init; }
        public string Text { get; init; }
    }

    /// <summary>
    /// 通过内存双工管道运行真实的官方 ModelContextProtocol Server 与 McpClient，
    /// 让集成测试走完整 JSON-RPC + 参数反序列化 + 工具调用链路。
    /// </summary>
    internal sealed class McpToolTestHarness : IDisposable
    {
        private readonly IHost _host;
        private readonly Pipe _clientToServer = new Pipe();
        private readonly Pipe _serverToClient = new Pipe();
        private readonly McpClient _client;
        private bool _disposed;

        public McpToolTestHarness(AgentBridgeClient bridgeClient, int defaultTimeoutMs = 3000)
        {
            var builder = Host.CreateEmptyApplicationBuilder(null);
            builder.Logging.SetMinimumLevel(LogLevel.None);
            builder.Services
                .AddAstralPartyMcpServer(bridgeClient, defaultTimeoutMs)
                .WithStreamServerTransport(_clientToServer.Reader.AsStream(), _serverToClient.Writer.AsStream());

            _host = builder.Build();
            _host.StartAsync().GetAwaiter().GetResult();

            var clientTransport = new StreamClientTransport(
                _clientToServer.Writer.AsStream(),
                _serverToClient.Reader.AsStream());

            _client = McpClient.CreateAsync(clientTransport).GetAwaiter().GetResult();
        }

        public McpClient Client => _client;
        public string Instructions => _client.ServerInstructions;

        public IReadOnlyList<TestToolDescriptor> ListTools()
        {
            var tools = _client.ListToolsAsync().GetAwaiter().GetResult();
            return tools.Select(t => new TestToolDescriptor
            {
                Name = t.Name,
                Title = t.Title ?? t.ProtocolTool?.Title ?? t.ProtocolTool?.Annotations?.Title,
                Description = t.Description,
                InputSchema = t.JsonSchema,
                ReadOnly = t.ProtocolTool?.Annotations?.ReadOnlyHint ?? false,
                Destructive = t.ProtocolTool?.Annotations?.DestructiveHint ?? false
            }).ToList();
        }

        public TestToolCallResult CallTool(string name, JsonElement arguments)
        {
            Dictionary<string, object> argDict = null;
            if (arguments.ValueKind == JsonValueKind.Object)
            {
                argDict = new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (var prop in arguments.EnumerateObject())
                {
                    argDict[prop.Name] = prop.Value.Clone();
                }
            }

            try
            {
                var result = _client.CallToolAsync(name, argDict).GetAwaiter().GetResult();
                string text = string.Join(
                    "\n",
                    result.Content.OfType<TextContentBlock>().Select(b => b.Text ?? string.Empty));
                return new TestToolCallResult
                {
                    IsError = result.IsError == true,
                    Text = text
                };
            }
            catch (McpException ex)
            {
                return new TestToolCallResult
                {
                    IsError = true,
                    Text = ex.Message
                };
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            try { _client.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3)); } catch { }
            try { _clientToServer.Writer.Complete(); } catch { }
            try { _serverToClient.Writer.Complete(); } catch { }
            try { _host.StopAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult(); } catch { }
            try { _host.Dispose(); } catch { }
        }
    }
}
