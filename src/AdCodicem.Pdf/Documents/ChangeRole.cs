namespace AdCodicem.Pdf.Documents;

/// <summary>What reaches an object in a revision (<see cref="ChangeRoles"/>).</summary>
/// <param name="Kind">The structure.</param>
/// <param name="Field">The index of the field it belongs to in <see cref="ChangeRoles.Fields"/>; −1 for none.</param>
/// <param name="Owner">
/// The number of the object that holds it — a page for its <c>/Annots</c> and their annotations, a field for its kids and its
/// appearances, an annotation for its appearances —; −1 for none, or a holder written direct.
/// </param>
internal readonly record struct ChangeRole(ChangeRoleKind Kind, int Field, int Owner);
