// DocFX's Markdown output is written for DocFX, and three things in it read badly once Docusaurus renders
// it. This rewrites them after the metadata step; see package.json.
//
// - Headings carry their anchor as inline HTML — `# <a id="AdCodicem_Pdf_Objects_PdfName"></a> Class
//   PdfName`. Docusaurus takes a page's title, its sidebar label and its table of contents from the heading
//   text, so every one of them showed the tag. The anchor becomes an explicit heading id instead, `{#…}`,
//   which keeps every existing link to it working.
// - Cross-references between generated pages are file names — `AdCodicem.Pdf.Objects.md` — which
//   Docusaurus fails to resolve, the dots in the name confusing its file-link handling. They become
//   extension-less sibling links.
// - A `<see cref>` DocFX could not resolve on its own is left as an empty `<xref>` element, so the
//   sentence around it simply lost a word. It becomes a link to the page, and the member, it names: in
//   this reference, in .NET's, or, for the contracts of AdCodicem.ValueObjects, which publishes no DocFX
//   cross-reference map and whose generator documents the members of every value object, in its own.
//
// And one thing Docusaurus takes for what it is not: a page whose name ends in `.Html`, that of the namespace
// AdCodicem.Pdf.Html, is written as a file of that very name, which the site's search does not find and a server
// does not take for a page. It is given an address of its own.

import { readdir, readFile, rm, writeFile } from "node:fs/promises";
import { existsSync } from "node:fs";
import path from "node:path";

const directory = path.join(import.meta.dirname, "..", "docs", "reference", "api");

if (!existsSync(directory)) {
  console.error(`No generated API reference at ${directory}; run the DocFX metadata step first.`);
  process.exit(1);
}

const files = (await readdir(directory)).filter((name) => name.endsWith(".md"));
const pages = new Set(files.map((name) => name.slice(0, -".md".length)));

const anchoredHeading = /^(#{1,6}) <a id="([^"]+)"><\/a> (.*)$/gm;
const fileLink = /\]\((?!https?:|#)(?:\.\/)?([^)\s]+?)\.md((?:\\?#)[^)]*)?\)/g;
const unresolvedReference = /<xref href="([^"]+)"[^>]*><\/xref>/g;

// The heading of every anchor, per page, read before anything is rewritten: an unresolved reference is
// displayed with the heading of the member it points at.
const headings = new Map();
for (const name of files) {
  const text = await readFile(path.join(directory, name), "utf8");
  const anchors = new Map();
  for (const [, , id, title] of text.matchAll(anchoredHeading)) anchors.set(id, title.trim());
  headings.set(name.slice(0, -".md".length), anchors);
}

// The address of a page: its name, unless Docusaurus would take the end of it for the extension of a file.
const addressOf = (page) => (/\.html?$/i.test(page) ? `${page}-namespace` : page);

// DocFX derives an anchor from a UID by replacing everything that is not a letter or a digit.
const anchorOf = (uid) => uid.replace(/[^A-Za-z0-9]/g, "_");

function resolveReference(match, href) {
  const uid = decodeURIComponent(href);

  // The page is the longest prefix of the UID that is a generated page: the type, for a member.
  const name = uid.replace(/\(.*$/, "");
  let page = name;
  while (page && !pages.has(page)) page = page.includes(".") ? page.slice(0, page.lastIndexOf(".")) : "";

  if (!page) {
    // Outside this library: the .NET reference has a page for every public type and member.
    if (uid.startsWith("System.")) {
      const short = name.slice(name.lastIndexOf(".") + 1);
      return `[${short}](https://learn.microsoft.com/dotnet/api/${name.toLowerCase()})`;
    }
    if (uid.startsWith("AdCodicem.ValueObjects.")) {
      // The type, and the member if any, `IValueObject.Validate`, without the arity DocFX writes into a generic type's UID.
      const member = name.replace(/^AdCodicem\.ValueObjects\.(?:Annotations\.)?/, "").replace(/`\d+/g, "");
      return `[${member}](https://adcodicem.github.io/AdCodicem.ValueObjects/)`;
    }
    return match;
  }

  const typeName = page.slice(page.lastIndexOf(".") + 1);
  if (page === uid) return `[${typeName}](${addressOf(page)})`;

  const anchor = anchorOf(uid);

  // A heading names a generic parameter as DocFX writes it, `IProgress<PdfProgress\>`: in a link's text the opening angle
  // bracket would start an element, so it is written as an entity there.
  const title = headings.get(page).get(anchor)?.replaceAll("<", "&lt;");
  return title ? `[${typeName}.${title}](${addressOf(page)}#${anchor})` : `[${typeName}](${addressOf(page)})`;
}

let rewritten = 0;

for (const name of files) {
  const file = path.join(directory, name);
  const original = await readFile(file, "utf8");

  const page = name.slice(0, -".md".length);
  const frontMatter = addressOf(page) === page ? "" : `---\nslug: ${addressOf(page)}\n---\n\n`;

  const updated = frontMatter + original
    .replace(anchoredHeading, (_, level, id, title) => `${level} ${title.trim()} {#${id}}`)
    // Only rewrite links whose target actually exists, so a genuinely broken one still shows up as broken.
    .replace(fileLink, (match, target, anchor) =>
      pages.has(target) ? `](${addressOf(target)}${anchor ? `#${anchor.replace(/^\\?#/, "").replaceAll("\\", "")}` : ""})` : match,
    )
    .replace(unresolvedReference, resolveReference);

  if (updated !== original) {
    await writeFile(file, updated, "utf8");
    rewritten += 1;
  }
}

// DocFX's own table of contents: the sidebar is built from the pages, and a stable release would otherwise
// freeze this file with them.
await rm(path.join(directory, "toc.yml"), { force: true });

console.log(`API reference: ${rewritten} of ${files.length} pages tidied.`);
