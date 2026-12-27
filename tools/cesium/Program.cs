// apcsm - CesiumLoader 模组全生命周期 CLI
// 命令解析由 System.CommandLine 驱动。

using System.CommandLine;
using Apcsm.Commands;

namespace Apcsm
{
    internal static class Program
    {
        private static Task<int> Main(string[] args)
        {
            string cmdName = GetCommandName();
            var root = new RootCommand("CesiumLoader 模组开发、预检、部署、调试与包分发 CLI (apcsm)");

            root.Add(NewCommand.Create(cmdName));
            root.Add(RefsCommand.Create());
            root.Add(SyncAndCheckCommands.CreateSync());
            root.Add(SyncAndCheckCommands.CreateCheck());
            root.Add(BuildAndPackageCommands.CreateBuild());
            root.Add(BuildAndPackageCommands.CreatePackage(cmdName));
            root.Add(DeployLogsShellCommands.CreateDeploy());
            root.Add(DeployLogsShellCommands.CreateLogs());
            root.Add(DeployLogsShellCommands.CreateShell());
            root.Add(DeployLogsShellCommands.CreateList());
            root.Add(DeployLogsShellCommands.CreateVerify());

            // Forge Hiynet 市场集成（认证 / 投稿 / 追踪 / 作品管理）
            root.Add(AuthCommands.Create());
            root.Add(PublishCommand.Create(cmdName));
            root.Add(SubmissionsCommands.Create());
            root.Add(WorksCommands.Create());

            return root.Parse(args).InvokeAsync();
        }

        private static string GetCommandName()
        {
            try
            {
                string path = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(path))
                {
                    string name = Path.GetFileNameWithoutExtension(path);
                    if (!string.IsNullOrEmpty(name) && !name.Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                        return name;
                }
            }
            catch { }
            return "apcsm";
        }
    }
}
