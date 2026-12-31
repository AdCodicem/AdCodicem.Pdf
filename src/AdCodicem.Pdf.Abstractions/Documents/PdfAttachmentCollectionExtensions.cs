using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Adds and replaces attachments described in place, by the methods of <see cref="IPdfAttachmentCollection"/> that take a specification.</summary>
public static class PdfAttachmentCollectionExtensions
{
    /// <summary>
    /// Attaches a file to the document as <see cref="IPdfAttachmentCollection.Add(PdfAttachmentSpec)"/> does, the file described as
    /// <paramref name="configure"/> builds it.
    /// </summary>
    /// <param name="attachments">The document's attachments.</param>
    /// <param name="fileName">The file's name.</param>
    /// <param name="content">Opens the file's bytes, at each save that writes them.</param>
    /// <param name="configure">
    /// Describes the file, from what <see cref="PdfAttachmentSpec(string, Func{Stream})"/> gives.
    /// </param>
    /// <returns>The attachment, as the document now lists it.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="attachments"/>, <paramref name="fileName"/>, <paramref name="content"/> or <paramref name="configure"/> is null.
    /// </exception>
    /// <exception cref="ArgumentException"><see cref="PdfAttachmentSpec"/> refuses the name or the content.</exception>
    public static PdfAttachment Add(
        this IPdfAttachmentCollection attachments, string fileName, Func<Stream> content, Action<PdfAttachmentSpecBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(attachments);
        return attachments.Add(PdfAttachmentSpecBuilder.Apply(new PdfAttachmentSpec(fileName, content), configure));
    }

    /// <summary>
    /// Attaches a file to the document as <see cref="IPdfAttachmentCollection.Add(PdfAttachmentSpec)"/> does, the file described as
    /// <paramref name="configure"/> builds it.
    /// </summary>
    /// <param name="attachments">The document's attachments.</param>
    /// <param name="fileName">The file's name.</param>
    /// <param name="content">The file's bytes, from the position the stream stands at now; the stream stays the caller's.</param>
    /// <param name="configure">
    /// Describes the file, from what <see cref="PdfAttachmentSpec(string, Stream)"/> gives.
    /// </param>
    /// <returns>The attachment, as the document now lists it.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="attachments"/>, <paramref name="fileName"/>, <paramref name="content"/> or <paramref name="configure"/> is null.
    /// </exception>
    /// <exception cref="ArgumentException"><see cref="PdfAttachmentSpec"/> refuses the name or the content.</exception>
    public static PdfAttachment Add(
        this IPdfAttachmentCollection attachments, string fileName, Stream content, Action<PdfAttachmentSpecBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(attachments);
        return attachments.Add(PdfAttachmentSpecBuilder.Apply(new PdfAttachmentSpec(fileName, content), configure));
    }

    /// <summary>
    /// Associates a file with a page as <see cref="IPdfAttachmentCollection.Add(PdfPageIndex, PdfAttachmentSpec)"/> does, the file described as
    /// <paramref name="configure"/> builds it.
    /// </summary>
    /// <param name="attachments">The document's attachments.</param>
    /// <param name="page">The page.</param>
    /// <param name="fileName">The file's name.</param>
    /// <param name="content">Opens the file's bytes, at each save that writes them.</param>
    /// <param name="configure">
    /// Describes the file, from what <see cref="PdfAttachmentSpec(string, Func{Stream})"/> gives.
    /// </param>
    /// <returns>The attachment, as the document now lists it.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="attachments"/>, <paramref name="fileName"/>, <paramref name="content"/> or <paramref name="configure"/> is null.
    /// </exception>
    /// <exception cref="ArgumentException"><see cref="PdfAttachmentSpec"/> refuses the name or the content.</exception>
    public static PdfAttachment Add(
        this IPdfAttachmentCollection attachments, PdfPageIndex page, string fileName, Func<Stream> content, Action<PdfAttachmentSpecBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(attachments);
        return attachments.Add(page, PdfAttachmentSpecBuilder.Apply(new PdfAttachmentSpec(fileName, content), configure));
    }

    /// <summary>
    /// Associates a file with a page as <see cref="IPdfAttachmentCollection.Add(PdfPageIndex, PdfAttachmentSpec)"/> does, the file described as
    /// <paramref name="configure"/> builds it.
    /// </summary>
    /// <param name="attachments">The document's attachments.</param>
    /// <param name="page">The page.</param>
    /// <param name="fileName">The file's name.</param>
    /// <param name="content">The file's bytes, from the position the stream stands at now; the stream stays the caller's.</param>
    /// <param name="configure">
    /// Describes the file, from what <see cref="PdfAttachmentSpec(string, Stream)"/> gives.
    /// </param>
    /// <returns>The attachment, as the document now lists it.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="attachments"/>, <paramref name="fileName"/>, <paramref name="content"/> or <paramref name="configure"/> is null.
    /// </exception>
    /// <exception cref="ArgumentException"><see cref="PdfAttachmentSpec"/> refuses the name or the content.</exception>
    public static PdfAttachment Add(
        this IPdfAttachmentCollection attachments, PdfPageIndex page, string fileName, Stream content, Action<PdfAttachmentSpecBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(attachments);
        return attachments.Add(page, PdfAttachmentSpecBuilder.Apply(new PdfAttachmentSpec(fileName, content), configure));
    }

    /// <summary>
    /// Pins a file on a page as <see cref="IPdfAttachmentCollection.Add(PdfPageIndex, PdfRectangle, PdfAttachmentSpec, PdfAttachmentIcon?)"/> does, the file described as
    /// <paramref name="configure"/> builds it.
    /// </summary>
    /// <param name="attachments">The document's attachments.</param>
    /// <param name="page">The page.</param>
    /// <param name="area">Where the annotation lies on it.</param>
    /// <param name="fileName">The file's name.</param>
    /// <param name="content">Opens the file's bytes, at each save that writes them.</param>
    /// <param name="configure">
    /// Describes the file, from what <see cref="PdfAttachmentSpec(string, Func{Stream})"/> gives.
    /// </param>
    /// <param name="icon">The icon the file is shown as; <see cref="PdfAttachmentIcon.PushPin"/> when null.</param>
    /// <returns>The attachment, as the document now lists it.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="attachments"/>, <paramref name="fileName"/>, <paramref name="content"/> or <paramref name="configure"/> is null.
    /// </exception>
    /// <exception cref="ArgumentException"><see cref="PdfAttachmentSpec"/> refuses the name or the content, or <paramref name="icon"/> is its type's default.</exception>
    public static PdfAttachment Add(
        this IPdfAttachmentCollection attachments, PdfPageIndex page, PdfRectangle area, string fileName, Func<Stream> content, Action<PdfAttachmentSpecBuilder> configure, PdfAttachmentIcon? icon = null)
    {
        ArgumentNullException.ThrowIfNull(attachments);
        return attachments.Add(page, area, PdfAttachmentSpecBuilder.Apply(new PdfAttachmentSpec(fileName, content), configure), icon);
    }

    /// <summary>
    /// Pins a file on a page as <see cref="IPdfAttachmentCollection.Add(PdfPageIndex, PdfRectangle, PdfAttachmentSpec, PdfAttachmentIcon?)"/> does, the file described as
    /// <paramref name="configure"/> builds it.
    /// </summary>
    /// <param name="attachments">The document's attachments.</param>
    /// <param name="page">The page.</param>
    /// <param name="area">Where the annotation lies on it.</param>
    /// <param name="fileName">The file's name.</param>
    /// <param name="content">The file's bytes, from the position the stream stands at now; the stream stays the caller's.</param>
    /// <param name="configure">
    /// Describes the file, from what <see cref="PdfAttachmentSpec(string, Stream)"/> gives.
    /// </param>
    /// <param name="icon">The icon the file is shown as; <see cref="PdfAttachmentIcon.PushPin"/> when null.</param>
    /// <returns>The attachment, as the document now lists it.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="attachments"/>, <paramref name="fileName"/>, <paramref name="content"/> or <paramref name="configure"/> is null.
    /// </exception>
    /// <exception cref="ArgumentException"><see cref="PdfAttachmentSpec"/> refuses the name or the content, or <paramref name="icon"/> is its type's default.</exception>
    public static PdfAttachment Add(
        this IPdfAttachmentCollection attachments, PdfPageIndex page, PdfRectangle area, string fileName, Stream content, Action<PdfAttachmentSpecBuilder> configure, PdfAttachmentIcon? icon = null)
    {
        ArgumentNullException.ThrowIfNull(attachments);
        return attachments.Add(page, area, PdfAttachmentSpecBuilder.Apply(new PdfAttachmentSpec(fileName, content), configure), icon);
    }

    /// <summary>
    /// Associates a file with an annotation as <see cref="IPdfAttachmentCollection.Add(PdfObjectId, PdfAttachmentSpec)"/> does, the file described as
    /// <paramref name="configure"/> builds it.
    /// </summary>
    /// <param name="attachments">The document's attachments.</param>
    /// <param name="annotation">The annotation.</param>
    /// <param name="fileName">The file's name.</param>
    /// <param name="content">Opens the file's bytes, at each save that writes them.</param>
    /// <param name="configure">
    /// Describes the file, from what <see cref="PdfAttachmentSpec(string, Func{Stream})"/> gives.
    /// </param>
    /// <returns>The attachment, as the document now lists it.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="attachments"/>, <paramref name="fileName"/>, <paramref name="content"/> or <paramref name="configure"/> is null.
    /// </exception>
    /// <exception cref="ArgumentException"><see cref="PdfAttachmentSpec"/> refuses the name or the content.</exception>
    public static PdfAttachment Add(
        this IPdfAttachmentCollection attachments, PdfObjectId annotation, string fileName, Func<Stream> content, Action<PdfAttachmentSpecBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(attachments);
        return attachments.Add(annotation, PdfAttachmentSpecBuilder.Apply(new PdfAttachmentSpec(fileName, content), configure));
    }

    /// <summary>
    /// Associates a file with an annotation as <see cref="IPdfAttachmentCollection.Add(PdfObjectId, PdfAttachmentSpec)"/> does, the file described as
    /// <paramref name="configure"/> builds it.
    /// </summary>
    /// <param name="attachments">The document's attachments.</param>
    /// <param name="annotation">The annotation.</param>
    /// <param name="fileName">The file's name.</param>
    /// <param name="content">The file's bytes, from the position the stream stands at now; the stream stays the caller's.</param>
    /// <param name="configure">
    /// Describes the file, from what <see cref="PdfAttachmentSpec(string, Stream)"/> gives.
    /// </param>
    /// <returns>The attachment, as the document now lists it.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="attachments"/>, <paramref name="fileName"/>, <paramref name="content"/> or <paramref name="configure"/> is null.
    /// </exception>
    /// <exception cref="ArgumentException"><see cref="PdfAttachmentSpec"/> refuses the name or the content.</exception>
    public static PdfAttachment Add(
        this IPdfAttachmentCollection attachments, PdfObjectId annotation, string fileName, Stream content, Action<PdfAttachmentSpecBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(attachments);
        return attachments.Add(annotation, PdfAttachmentSpecBuilder.Apply(new PdfAttachmentSpec(fileName, content), configure));
    }

    /// <summary>
    /// Replaces an attachment as <see cref="IPdfAttachmentCollection.Replace"/> does, the file described as
    /// <paramref name="configure"/> builds it.
    /// </summary>
    /// <param name="attachments">The document's attachments.</param>
    /// <param name="attachment">The attachment replaced, as the collection listed it.</param>
    /// <param name="fileName">The file's name.</param>
    /// <param name="content">Opens the file's bytes, at each save that writes them.</param>
    /// <param name="configure">
    /// Describes the file, from what <see cref="PdfAttachmentSpec(string, Func{Stream})"/> gives.
    /// </param>
    /// <returns>The attachment, as the document now lists it.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="attachments"/>, <paramref name="attachment"/>, <paramref name="fileName"/>, <paramref name="content"/> or <paramref name="configure"/> is null.
    /// </exception>
    /// <exception cref="ArgumentException"><see cref="PdfAttachmentSpec"/> refuses the name or the content.</exception>
    public static PdfAttachment Replace(
        this IPdfAttachmentCollection attachments, PdfAttachment attachment, string fileName, Func<Stream> content, Action<PdfAttachmentSpecBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(attachments);
        return attachments.Replace(attachment, PdfAttachmentSpecBuilder.Apply(new PdfAttachmentSpec(fileName, content), configure));
    }

    /// <summary>
    /// Replaces an attachment as <see cref="IPdfAttachmentCollection.Replace"/> does, the file described as
    /// <paramref name="configure"/> builds it.
    /// </summary>
    /// <param name="attachments">The document's attachments.</param>
    /// <param name="attachment">The attachment replaced, as the collection listed it.</param>
    /// <param name="fileName">The file's name.</param>
    /// <param name="content">The file's bytes, from the position the stream stands at now; the stream stays the caller's.</param>
    /// <param name="configure">
    /// Describes the file, from what <see cref="PdfAttachmentSpec(string, Stream)"/> gives.
    /// </param>
    /// <returns>The attachment, as the document now lists it.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="attachments"/>, <paramref name="attachment"/>, <paramref name="fileName"/>, <paramref name="content"/> or <paramref name="configure"/> is null.
    /// </exception>
    /// <exception cref="ArgumentException"><see cref="PdfAttachmentSpec"/> refuses the name or the content.</exception>
    public static PdfAttachment Replace(
        this IPdfAttachmentCollection attachments, PdfAttachment attachment, string fileName, Stream content, Action<PdfAttachmentSpecBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(attachments);
        return attachments.Replace(attachment, PdfAttachmentSpecBuilder.Apply(new PdfAttachmentSpec(fileName, content), configure));
    }
}
