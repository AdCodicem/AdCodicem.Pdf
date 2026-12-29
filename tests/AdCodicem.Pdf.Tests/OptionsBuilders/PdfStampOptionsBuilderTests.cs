using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfStampOptionsBuilderTests() : OptionsBuilderTests<PdfStampOptions, PdfStampOptionsBuilder>()
{
    protected override PdfStampOptionsBuilder Create() => PdfStampOptions.CreateBuilder();

    protected override PdfStampOptions Defaults => PdfStampOptions.Default;

    protected override PdfStampOptionsBuilder ToBuilder(PdfStampOptions options) => options.ToBuilder();

    protected override PdfStampOptions Build(PdfStampOptionsBuilder builder) => builder.Build();
}
