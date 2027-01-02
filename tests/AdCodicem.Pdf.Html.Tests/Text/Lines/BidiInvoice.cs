namespace AdCodicem.Pdf.Html.Tests.Text.Lines;

/// <summary>An invoice in French whose client has a name and an address read from right to left.</summary>
internal static class BidiInvoice
{
    /// <summary>What it says in French, a line each.</summary>
    internal static IReadOnlyList<string> French { get; } =
    [
        "Facture n° FA-2027-0042 du 12/01/2027",
        "Émise par : 12 rue de l’Église, 75001 Paris",
        "Prestation de conseil, 12 jours à 850,00 €",
        "Total TTC : 12 240,00 €",
        "IBAN FR76 3000 6000 0112 3456 7890 189",
    ];

    /// <summary>Writes the body of the invoice.</summary>
    /// <param name="direction">The <c>dir</c> of what is of the client.</param>
    /// <param name="client">The lines of its name and of its address.</param>
    internal static string Write(string direction, IEnumerable<string> client) =>
        $"""
        <div style="margin: 40px; width: 700px">
        <div style="font-size: 24px">{French[0]}</div>
        <div style="margin: 20px 0; width: 400px">{string.Concat(client.Select(line => $"<div dir={direction}>{line}</div>"))}</div>
        <div>{French[1]}</div>
        <div>{French[2]}</div>
        <div>Client : <bdi>{client.First()}</bdi></div>
        <div style="text-align: end">{French[3]}</div>
        <div style="margin-top: 20px">{French[4]}</div>
        </div>
        """;
}
