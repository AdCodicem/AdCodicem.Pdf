using AdCodicem.Pdf.Benchmarks.Comparison;
using BenchmarkDotNet.Running;

// `--export DIR` runs every scenario once per library and document, writes each output under DIR for the fidelity check
// (cli/compare.py), and lists what each library refused; any other argument goes to BenchmarkDotNet.
if (args is ["--export", var directory])
{
    return OutputExport.Run(directory);
}

BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
return 0;

/// <summary>Entry point marker for the benchmark switcher.</summary>
public sealed partial class Program;
