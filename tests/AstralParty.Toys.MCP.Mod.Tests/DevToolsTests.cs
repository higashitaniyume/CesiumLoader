using AstralParty.Toys.MCP.Shared;
using AstralParty.Toys.MCP.Mod.Bridge;
using Xunit;

namespace AstralParty.Toys.MCP.Mod.Tests
{
    public sealed class DevToolsTests
    {
        [Theory]
        [InlineData(AgentBridgeLayout.Tool.Ping, true)]
        [InlineData(AgentBridgeLayout.Tool.DevMods, true)]
        [InlineData(AgentBridgeLayout.Tool.DevDiagnostics, true)]
        [InlineData(AgentBridgeLayout.Tool.DevInspectUi, true)]
        [InlineData(AgentBridgeLayout.Tool.ThrowDice, false)]
        [InlineData(AgentBridgeLayout.Tool.Move, false)]
        [InlineData(AgentBridgeLayout.Tool.UseCard, false)]
        public void IsReadOnlyTool_ClassifiesDevToolsAccurately(string tool, bool expected)
        {
            Assert.Equal(expected, AgentBridgeLayout.IsReadOnlyTool(tool));
        }

        [Fact]
        public void CommandParser_ParsesDevInspectUiArguments()
        {
            string json = "{\"schema\":1,\"id\":\"c-1\",\"seq\":1,\"tool\":\"dev_inspect_ui\",\"args\":{\"maxDepth\":3,\"maxNodes\":50,\"filter\":\"Battle\"}}";
            BridgeCommand cmd;
            string err;
            Assert.True(BridgeCommandParser.TryParse(json, out cmd, out err), err);

            Assert.NotNull(cmd);
            Assert.Equal(AgentBridgeLayout.Tool.DevInspectUi, cmd.Tool);
            Assert.Equal(3, cmd.GetInt("maxDepth", 4));
            Assert.Equal(50, cmd.GetInt("maxNodes", 200));
            Assert.Equal("Battle", cmd.GetString("filter", null));
        }
    }
}
