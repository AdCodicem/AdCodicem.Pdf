using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Layers;

/// <summary>The names optional content is written with (ISO 32000-1, 8.11).</summary>
internal static class LayerKeys
{
    public static readonly PdfName OCProperties = OptionalContentMerge.OCProperties;
    public static readonly PdfName OCGs = OptionalContentMerge.OCGs;
    public static readonly PdfName OC = PdfName.Get("OC");
    public static readonly PdfName OCG = PdfName.Get("OCG");
    public static readonly PdfName OCMD = PdfName.Get("OCMD");
    public static readonly PdfName Properties = PdfName.Get("Properties");
    public static readonly PdfName P = PdfName.Get("P");
    public static readonly PdfName VE = PdfName.Get("VE");
    public static readonly PdfName Name = PdfName.Get("Name");
    public static readonly PdfName Intent = PdfName.Get("Intent");
    public static readonly PdfName Usage = PdfName.Get("Usage");
    public static readonly PdfName Creator = PdfName.Get("Creator");
    public static readonly PdfName CreatorInfo = PdfName.Get("CreatorInfo");
    public static readonly PdfName Subtype = PdfName.Get("Subtype");
    public static readonly PdfName SubType = PdfName.Get("SubType");
    public static readonly PdfName View = PdfName.Get("View");
    public static readonly PdfName ViewState = PdfName.Get("ViewState");
    public static readonly PdfName Print = PdfName.Get("Print");
    public static readonly PdfName PrintState = PdfName.Get("PrintState");
    public static readonly PdfName Export = PdfName.Get("Export");
    public static readonly PdfName ExportState = PdfName.Get("ExportState");
    public static readonly PdfName Zoom = PdfName.Get("Zoom");
    public static readonly PdfName Min = PdfName.Get("min");
    public static readonly PdfName Max = PdfName.Get("max");
    public static readonly PdfName Language = PdfName.Get("Language");
    public static readonly PdfName Lang = PdfName.Get("Lang");
    public static readonly PdfName Preferred = PdfName.Get("Preferred");
    public static readonly PdfName User = PdfName.Get("User");
    public static readonly PdfName PageElement = PdfName.Get("PageElement");
    public static readonly PdfName D = PdfName.Get("D");
    public static readonly PdfName Configs = PdfName.Get("Configs");
    public static readonly PdfName BaseState = PdfName.Get("BaseState");
    public static readonly PdfName Unchanged = PdfName.Get("Unchanged");
    public static readonly PdfName On = PdfName.Get("ON");
    public static readonly PdfName Off = PdfName.Get("OFF");
    public static readonly PdfName AS = PdfName.Get("AS");
    public static readonly PdfName Event = PdfName.Get("Event");
    public static readonly PdfName Category = PdfName.Get("Category");
    public static readonly PdfName Order = PdfName.Get("Order");
    public static readonly PdfName RBGroups = PdfName.Get("RBGroups");
    public static readonly PdfName Locked = PdfName.Get("Locked");

    /// <summary>The entry of a layer that says it was created for marks (<see cref="MarkLayers"/>), under the library's developer prefix (ISO 32000-2, Annex E).</summary>
    public static readonly PdfName Mark = PdfName.Get("ADCP_Layer");

    /// <summary>The intent of the layers that a configuration which considers none is to consider, under the same prefix: no other layer has it.</summary>
    public static readonly PdfName OwnIntent = PdfName.Get("ADCP_Layer");
}
