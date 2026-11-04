using System.CommandLine;

using Bulwark.Core;

var versionCommand = new Command("version", "显示壁垒版本号");
versionCommand.SetAction(_ => Console.WriteLine(ProductInfo.Version));

var rootCommand = new RootCommand("壁垒命令行工具") { versionCommand };

return rootCommand.Parse(args).Invoke();
