namespace AdCodicem.Pdf.Html.Resources;

/// <summary>Resolves the addresses a document or a stylesheet names, as the URL Standard does where it has an address of its own, and against the places otherwise.</summary>
/// <remarks>Nothing is opened, nor looked at, here: an address whose form hides where it leads is refused before any place is asked.</remarks>
internal static class AddressResolver
{
    private const string TooLong = "It is longer than 8192 characters.";

    private const string OtherMachine = "It names another machine or a device, not a file under a place allowed.";

    /// <summary>Resolves the address of a resource.</summary>
    /// <param name="text">The address, as it is written.</param>
    /// <param name="from">The address of what names it: <see cref="ResourceAddress.Root"/>, a <c>base</c>'s, or a stylesheet's.</param>
    /// <returns>The address.</returns>
    public static ResourceAddress Resolve(string text, ResourceAddress from)
    {
        var address = ResolveBase(text, from);
        return address switch
        {
            PlacedAddress { Path: "" } => new RefusedAddress(text, "It names a folder, not a file."),

            // ./a.css:b is a file with a colon in its name, not an address of the scheme a.css.
            FileAddress { Drive: "", Path: [_, ':', '/', ..] } => new RefusedAddress(text, HtmlResourceAddress.ColonRule),
            PlacedAddress when HtmlResourceAddress.SchemeLengthOf(address.Text) > 0 => new RefusedAddress(text, HtmlResourceAddress.ColonRule),
            PlacedAddress or FileAddress or OtherAddress when !HtmlResourceAddress.TryCreate(address.Text, out _, out var validation) => new RefusedAddress(text, $"{validation.ErrorMessage}"),
            PlacedAddress or FileAddress or OtherAddress or DataAddress or RefusedAddress or UnreadableAddress => address,
        };
    }

    /// <summary>Resolves the address other addresses are relative to, which may name a folder.</summary>
    /// <param name="text">The address, as it is written.</param>
    /// <param name="from">The address of what names it.</param>
    /// <returns>The address.</returns>
    public static ResourceAddress ResolveBase(string text, ResourceAddress from)
    {
        var cleaned = Cleaned(text);
        var fragment = cleaned.IndexOf('#', StringComparison.Ordinal);
        var address = fragment < 0 ? cleaned : cleaned[..fragment];
        var scheme = address.AsSpan(0, HtmlResourceAddress.SchemeLengthOf(address));

        // Without this, every address of a document is as long as the base it starts from, which may be half of the document.
        if (address.Length > HtmlResourceAddress.MaxCharacters && !scheme.Equals("data", StringComparison.OrdinalIgnoreCase))
        {
            return new RefusedAddress(text, TooLong);
        }

        var resolved = scheme switch
        {
            "" => Relative(text, address, from),
            _ when scheme.Equals("data", StringComparison.OrdinalIgnoreCase) => new DataAddress(address),
            _ when scheme.Equals("file", StringComparison.OrdinalIgnoreCase) => File(text, address.AsSpan("file:".Length)),
            [_] => new RefusedAddress(text, "It is a path of Windows, not an address."),

            // https:a.css is relative for a browser under an https address: nobody writes it, and it is none here.
            // Uri has readings of its own: what it reads is held to the scheme that is written.
            _ when Uri.TryCreate(address, UriKind.Absolute, out var uri) && scheme.Equals(uri.Scheme, StringComparison.OrdinalIgnoreCase) => new OtherAddress(uri),
            _ => new UnreadableAddress(text),
        };

        return resolved is PlacedAddress or FileAddress or OtherAddress && resolved.Text.Length > HtmlResourceAddress.MaxCharacters ? new RefusedAddress(text, TooLong) : resolved;
    }

    private static ResourceAddress Relative(string text, string address, ResourceAddress from)
    {
        var mark = address.IndexOf('?', StringComparison.Ordinal);
        var (path, query) = mark < 0 ? (address, string.Empty) : (address[..mark], address[mark..]);
        var namesMachine = path is ['/' or '\\', '/' or '\\', ..];

        return from switch
        {
            PlacedAddress or FileAddress when namesMachine => new RefusedAddress(text, OtherMachine),
            PlacedAddress placed => new PlacedAddress(AddressPath.Follow(placed.Path, path), query.Replace("\\", "%5C", StringComparison.Ordinal)),
            FileAddress file => new FileAddress(file.Drive, AddressPath.Follow(file.Path, path)),
            OtherAddress other => Other(text, path, query, other.Uri),
            DataAddress => new RefusedAddress(text, "It is relative, and what names it is a data: address, which has no others under it."),
            RefusedAddress refused => new RefusedAddress(text, $"It is relative to {AddressQuote.Of(refused.Text)}, which is refused: {refused.Reason}"),
            UnreadableAddress unreadable => new RefusedAddress(text, $"It is relative to {AddressQuote.Of(unreadable.Text)}, which is no address."),
        };
    }

    /// <summary>Resolves a path under an address that has a scheme of its own.</summary>
    private static ResourceAddress Other(string text, string path, string query, Uri from)
    {
        // A path that starts with no separator has no others beside it, as a mail's address (URL Standard, 4.1, opaque path).
        if (!from.AbsoluteUri.AsSpan(from.Scheme.Length + 1).StartsWith('/'))
        {
            return new RefusedAddress(text, "It is relative to an address that has no others under it.");
        }

        // As a browser reads them: Uri would take \\server\ for a file of that machine, whatever the address it is under.
        path = path.Replace('\\', '/');

        if (path.StartsWith("//", StringComparison.Ordinal))
        {
            path = $"//{path.AsSpan().TrimStart('/')}";
        }

        try
        {
            return Uri.TryCreate(from, path + query, out var uri) && uri.Scheme == from.Scheme ? new OtherAddress(uri) : new UnreadableAddress(text);
        }
        catch (ArgumentException)
        {
            // Uri fails instead of saying no where vsmacros://a names a machine.
            return new UnreadableAddress(text);
        }
    }

    /// <summary>Resolves what follows <c>file:</c>.</summary>
    private static ResourceAddress File(string text, ReadOnlySpan<char> address)
    {
        var query = address.IndexOf('?');
        var path = query < 0 ? address : address[..query];

        if (path is ['/' or '\\', '/' or '\\', .. var authority])
        {
            var end = authority.IndexOfAny('/', '\\');
            var host = end < 0 ? authority : authority[..end];

            // A drive stands where a machine would in file://C:/, which browsers read as the drive.
            if (host.IsEmpty || host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            {
                path = end < 0 ? "/" : authority[end..];
            }
            else if (IsDrive(host))
            {
                path = authority;
            }
            else
            {
                return new RefusedAddress(text, OtherMachine);
            }
        }
        else if (path is not ['/' or '\\', ..])
        {
            return new RefusedAddress(text, "It is a file: address with no full path.");
        }

        if (path is ['/' or '\\', '/' or '\\', ..])
        {
            return new RefusedAddress(text, OtherMachine);
        }

        path = path.TrimStart("/\\");
        return path.Length >= 2 && IsDrive(path[..2]) && path is [_, _] or [_, _, '/' or '\\', ..]
            ? new FileAddress($"{char.ToUpperInvariant(path[0])}:/", AddressPath.Follow(string.Empty, path[2..]))
            : new FileAddress(string.Empty, AddressPath.Follow(string.Empty, path));
    }

    private static bool IsDrive(ReadOnlySpan<char> text) => text is [var letter, ':'] && char.IsAsciiLetter(letter);

    /// <summary>Takes from an address what the URL Standard reads as no part of it (4.4, basic URL parser): the controls and the spaces around it, and its tabs and line breaks.</summary>
    private static string Cleaned(string address)
    {
        var (start, end) = (0, address.Length);

        while (start < end && address[start] <= ' ')
        {
            start++;
        }

        while (end > start && address[end - 1] <= ' ')
        {
            end--;
        }

        var trimmed = address[start..end];
        return trimmed.AsSpan().ContainsAny('\t', '\n', '\r') ? string.Concat(trimmed.Split('\t', '\n', '\r')) : trimmed;
    }
}
