using AdCodicem.Pdf.Cli;

// The tool runs on a thread of its own, with the 8 MiB stack of a main thread on Linux and macOS. Under Native AOT on
// musl the main thread's stack is taken to be the few pages it has touched so far, so the runtime's check of the room
// left fails from the first nested object and every document reads as nested too deep (#1075); and one size gives the
// same room on every system, Windows included, whose main thread has 1.5 MiB.
const int StackSize = 8 * 1024 * 1024;
var exitCode = 0;
var tool = new Thread(
    () =>
    {
        using var console = new ToolConsole(Console.OpenStandardOutput(), Console.OpenStandardError());
        exitCode = (int)ToolApplication.CreateDefault().Run(args, console);
    },
    StackSize);
tool.Start();
tool.Join();
return exitCode;
