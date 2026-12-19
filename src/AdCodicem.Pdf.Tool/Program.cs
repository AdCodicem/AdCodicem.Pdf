using AdCodicem.Pdf.Cli;

using var console = new ToolConsole(Console.OpenStandardOutput(), Console.OpenStandardError());
return (int)ToolApplication.CreateDefault().Run(args, console);
