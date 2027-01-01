namespace AdCodicem.Pdf.Html.Style;

/// <summary>Gives the values of custom properties.</summary>
internal interface ICustomProperties
{
    /// <summary>Finds the value of one.</summary>
    /// <param name="name">Its name, hyphens included.</param>
    /// <returns>The value; null where it has none, which CSS Custom Properties 1 calls the guaranteed-invalid value.</returns>
    CustomPropertyValue? Find(CustomPropertyName name);
}
