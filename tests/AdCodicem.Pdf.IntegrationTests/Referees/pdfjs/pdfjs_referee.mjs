// pdf.js as a referee: what a viewer built on it shows of a document (docs/corpus.md, The referees).
//
// node pdfjs_referee.mjs <command> <file>...
//
// Prints one JSON line per file, in the order given: {"file": ..., <the command's answer>}, or {"file": ..., "error": ...}
// when pdf.js cannot open the file or answer, so one bad file does not hide the others' answers.
//
//   optional-content  the default configuration pdf.js applies: name, creator, each group in /OCGs order with its name
//                     and whether it is visible, and the order the layers panel shows, groups named, labels kept
//   pagelabels        doc.getPageLabels() as it returns it: one label per page, or null when the document has none
//   navigation        where the bookmarks and links lead: the outline depth first — title, depth, and the page its
//                     destination opens through getDestination and getPageIndex —, each page's links (the page, or the
//                     URL), and each page's rotation
//   outline           doc.getOutline() depth first: title, depth, the page its destination opens, the destination's fit and
//                     operands where it is explicit, its color as three bytes, bold, italic, whether items are below it
//                     and shown at first, its URL as written, whether the URL opens a window, and its attachment's name
//   openaction        doc.getOpenAction(): the page its explicit destination opens through getPageIndex, its fit's name and
//                     the operands after it as written, or the named action it runs; null when pdf.js reads none
import { readFile } from "node:fs/promises";
import { getDocument, VerbosityLevel } from "pdfjs-dist/legacy/build/pdf.mjs";

// pdf.js prints what it has to say through console.log: standard output carries the answers alone.
console.log = (...values) => console.error(...values);

const commands = {
  "optional-content": optionalContent,
  pagelabels: pageLabels,
  navigation,
  outline: outlineItems,
  openaction: openAction,
};

async function optionalContent(document) {
  const config = await document.getOptionalContentConfig();
  const names = new Map();

  for (const [id, group] of config) {
    names.set(id, group.name);
  }

  // Names resolved once all are known: a radio-button set may name a group listed after the one that holds it.
  const groups = [];

  for (const [, group] of config) {
    groups.push({
      name: group.name,
      visible: group.visible,
      radio: group.rbGroups.map((members) => [...members].map((member) => names.get(member) ?? member)),
    });
  }

  const order = config.getOrder();
  return {
    name: config.name,
    creator: config.creator,
    groups,
    order: order === null ? null : named(order, names),
  };
}

function named(order, names) {
  return order.map((entry) => {
    if (Array.isArray(entry)) {
      return named(entry, names);
    }

    if (entry !== null && typeof entry === "object") {
      return { name: entry.name, order: named(entry.order, names) };
    }

    return names.get(entry) ?? entry;
  });
}

async function pageLabels(document) {
  return { labels: await document.getPageLabels() };
}

// The page a destination opens, counted from 0: an explicit one's page object through getPageIndex, a named one first
// through getDestination; null for none, or for one pdf.js cannot resolve.
async function pageOf(document, destination) {
  try {
    const explicit = typeof destination === "string" ? await document.getDestination(destination) : destination;

    if (!Array.isArray(explicit) || explicit.length === 0) {
      return null;
    }

    const target = explicit[0];

    if (Number.isInteger(target)) {
      return target;
    }

    return target !== null && typeof target === "object" ? await document.getPageIndex(target) : null;
  } catch {
    return null;
  }
}

async function openAction(document) {
  // A Map in pdf.js 6, a plain object before it.
  const opened = await document.getOpenAction();
  const entry = (key) => (opened instanceof Map ? opened.get(key) : opened?.[key]);
  const destination = entry("dest");

  if (!Array.isArray(destination)) {
    return { page: null, fit: null, operands: [], action: entry("action") ?? null };
  }

  return {
    page: await pageOf(document, destination),
    fit: destination[1]?.name ?? null,
    operands: destination.slice(2),
    action: null,
  };
}

async function outlineItems(document) {
  const outline = [];
  const stack = ((await document.getOutline()) ?? []).map((item) => [item, 0]).reverse();

  while (stack.length > 0) {
    const [item, depth] = stack.pop();
    const explicit = Array.isArray(item.dest) ? item.dest : null;
    outline.push({
      title: item.title,
      depth,
      page: item.dest == null ? null : await pageOf(document, item.dest),
      fit: explicit?.[1]?.name ?? null,
      operands: explicit?.slice(2) ?? [],
      color: [...item.color],
      bold: item.bold,
      italic: item.italic,
      open: item.items.length > 0 && item.count > 0,
      uri: item.unsafeUrl ?? item.url ?? null,
      attachment: item.attachment?.filename ?? null,
    });

    for (let i = item.items.length - 1; i >= 0; i--) {
      stack.push([item.items[i], depth + 1]);
    }
  }

  return { outline };
}

async function navigation(document) {
  const outline = [];
  const stack = ((await document.getOutline()) ?? []).map((item) => [item, 0]).reverse();

  while (stack.length > 0) {
    const [item, depth] = stack.pop();
    outline.push({ title: item.title, depth, page: item.dest == null ? null : await pageOf(document, item.dest) });

    for (let i = item.items.length - 1; i >= 0; i--) {
      stack.push([item.items[i], depth + 1]);
    }
  }

  const links = [];
  const rotations = [];

  for (let index = 1; index <= document.numPages; index++) {
    const page = await document.getPage(index);
    rotations.push(page.rotate);
    const listed = [];

    for (const annotation of await page.getAnnotations({ intent: "display" })) {
      if (annotation.subtype !== "Link") {
        continue;
      }

      const uri = annotation.unsafeUrl ?? annotation.url;
      listed.push(uri ? { page: null, uri } : { page: annotation.dest == null ? null : await pageOf(document, annotation.dest), uri: null });
    }

    links.push(listed);
  }

  return { outline, links, rotations };
}

async function answer(command, file) {
  const data = new Uint8Array(await readFile(file));
  const task = getDocument({ data, verbosity: VerbosityLevel.ERRORS, isEvalSupported: false, disableFontFace: true });

  try {
    const document = await task.promise;
    return { file, ...(await command(document)) };
  } finally {
    await task.destroy();
  }
}

const [name, ...files] = process.argv.slice(2);
const command = commands[name];

if (command === undefined || files.length === 0) {
  process.stderr.write(`usage: pdfjs_referee.mjs <${Object.keys(commands).join("|")}> <file>...\n`);
  process.exit(2);
}

for (const file of files) {
  let line;

  try {
    line = await answer(command, file);
  } catch (error) {
    line = { file, error: String(error?.message ?? error) };
  }

  process.stdout.write(`${JSON.stringify(line)}\n`);
}
