using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>What a box is to a table (CSS Display 3, section 2.4).</summary>
internal enum TableRole
{
    /// <summary>Nothing: what is in it is a flow of its own.</summary>
    None,

    /// <summary>The table.</summary>
    Table,

    /// <summary>Its title.</summary>
    Caption,

    /// <summary>A group of columns.</summary>
    ColumnGroup,

    /// <summary>A column, which holds nothing.</summary>
    Column,

    /// <summary>A group of rows.</summary>
    RowGroup,

    /// <summary>A row.</summary>
    Row,

    /// <summary>A cell, whose content is a flow.</summary>
    Cell,
}

/// <summary>Says which boxes of a table are in which.</summary>
internal static class TableRoles
{
    /// <summary>Gives the role a box asks for.</summary>
    /// <param name="display">Its <c>display</c>.</param>
    /// <returns>The role.</returns>
    internal static TableRole Of(Keyword display) => display switch
    {
        Keyword.Table or Keyword.InlineTable => TableRole.Table,
        Keyword.TableCaption => TableRole.Caption,
        Keyword.TableColumnGroup => TableRole.ColumnGroup,
        Keyword.TableColumn => TableRole.Column,
        Keyword.TableHeaderGroup or Keyword.TableRowGroup or Keyword.TableFooterGroup => TableRole.RowGroup,
        Keyword.TableRow => TableRole.Row,
        Keyword.TableCell => TableRole.Cell,
        _ => TableRole.None,
    };

    /// <summary>Gives whether a box holds rows, cells or columns, and no flow.</summary>
    /// <param name="role">What it is.</param>
    /// <returns>Whether it does.</returns>
    internal static bool IsStructure(TableRole role) => role is not (TableRole.None or TableRole.Caption or TableRole.Cell);

    /// <summary>Gives whether a box is to be in a table: one is put around it where there is none.</summary>
    /// <param name="role">What it is.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsPart(TableRole role) => role is not (TableRole.None or TableRole.Table);
}
