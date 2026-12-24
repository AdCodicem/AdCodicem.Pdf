using AdCodicem.Pdf.Cli;

using var console = new ToolConsole(Console.OpenStandardOutput(), Console.OpenStandardError(), () => OutputFile.Of(1));
return (int)ToolApplication.CreateDefault().Run(args, console);
