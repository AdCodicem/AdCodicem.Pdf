using System.Diagnostics.CodeAnalysis;

// The generator is a tool, not the library: codecov.yml measures src/ only.
[assembly: ExcludeFromCodeCoverage(Justification = "A development tool; its tests assert what it generates, not how much of it runs.")]
