// pdf.js as a referee: what a viewer built on it shows of a document (docs/corpus.md, The referees).
//
// node pdfjs_referee.mjs <command> <file>...
//
// Prints one JSON line per file, in the order given: {"file": ..., <the command's answer>}, or {"file": ..., "error": ...}
// when pdf.js cannot open the file or answer, so one bad file does not hide the others' answers.
//
//   optional-content  the default configuration pdf.js applies: name, creator, each group in /OCGs order with its name
//                     and whether it is visible, and the order the layers panel shows, groups named, labels kept
//   layers            under each of pdf.js's two intents, display and print: whether each group is visible, in /OCGs order; and
//                     for each page, whether each content its operators mark as optional is, a form or an image that has an /OC
//                     among them, in the order they are drawn, annotations aside
//   shown             what each page draws on a display once the contents pdf.js hides are passed over, annotations aside: in
//                     order, each text shown, as its characters, and the name of each other operator that paints
//   pagelabels        doc.getPageLabels() as it returns it: one label per page, or null when the document has none
//   navigation        where the bookmarks and links lead: the outline depth first — title, depth, and the page its
//                     destination opens through getDestination and getPageIndex —, each page's links (the page, or the
//                     URL), and each page's rotation
//   outline           doc.getOutline() depth first: title, depth, the page its destination opens, the destination's fit and
//                     operands where it is explicit, its color as three bytes, bold, italic, whether items are below it
//                     and shown at first, its URL as written, and its attachment's name
//   openaction        doc.getOpenAction(): the page its explicit destination opens through getPageIndex, its fit's name and
//                     the operands after it as written, or the named action it runs; null when pdf.js reads none
//   places            each page's size as shown, and in points from its upper-left corner as shown, the corners of each link and
//                     the point each link and each bookmark opens on its page, a coordinate its destination leaves out null
//   annotations       every annotation of every page: its page, object, subtype, rectangle, flags, author, contents, popup, and
//                     what it answers and how, then the size and the color its editor opens a free text with, each null where
//                     pdf.js says nothing of it
//   links             each page's links: the page each opens, or its URL as written, and its quadrilaterals' corners as pdf.js has
//                     them, null where the link has none it reads
//   replies           every note of every page: its page, its object, its text, what it answers and how, the
//                     state it gives and the model the state belongs to, each null where pdf.js says nothing of it
//   drawn             the first page as it is drawn on a screen and as it is printed, each a hash of its pixels
//
// render LIST         draws each page LIST names, a line each - the document, the page from 0, the PNG file to write, and what it is drawn
//                     for, display or print, parted by tabs -, at 150 dpi, its annotations with it
import { createHash } from "node:crypto";
import { readFile, writeFile } from "node:fs/promises";
import { AnnotationMode, getDocument, OPS, VerbosityLevel } from "pdfjs-dist/legacy/build/pdf.mjs";

// pdf.js prints what it has to say through console.log: standard output carries the answers alone.
console.log = (...values) => console.error(...values);

const commands = {
  "optional-content": optionalContent,
  layers: layerStates,
  shown,
  pagelabels: pageLabels,
  navigation,
  outline: outlineItems,
  openaction: openAction,
  places,
  annotations,
  links,
  replies,
  drawn,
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

async function layerStates(document) {
  const configs = [];

  for (const intent of ["display", "print"]) {
    configs.push(await document.getOptionalContentConfig({ intent }));
  }

  const pages = [];

  for (let index = 1; index <= document.numPages; index++) {
    const page = await document.getPage(index);
    const { fnArray, argsArray } = await page.getOperatorList({ annotationMode: AnnotationMode.DISABLE });
    const contents = [];

    for (let at = 0; at < fnArray.length; at++) {
      if (fnArray[at] === OPS.beginMarkedContentProps && argsArray[at][0] === "OC") {
        contents.push(configs.map((config) => config.isVisible(argsArray[at][1])));
      }
    }

    pages.push(contents);
    page.cleanup();
  }

  return { groups: configs.map((config) => [...config].map(([, group]) => group.visible)), pages };
}

async function shown(document) {
  const config = await document.getOptionalContentConfig();
  const names = new Map(Object.entries(OPS).map(([name, code]) => [code, name]));
  const pages = [];

  for (let index = 1; index <= document.numPages; index++) {
    const page = await document.getPage(index);
    const { fnArray, argsArray } = await page.getOperatorList({ annotationMode: AnnotationMode.DISABLE });
    const drawn = [];
    const sections = [];

    for (let at = 0; at < fnArray.length; at++) {
      const name = names.get(fnArray[at]);

      if (name === "beginMarkedContent" || name === "beginMarkedContentProps") {
        sections.push(argsArray[at][0] === "OC" && !config.isVisible(argsArray[at][1]));
      } else if (name === "endMarkedContent") {
        sections.pop();
      } else if (sections.includes(true)) {
        continue;
      } else if (name === "showText") {
        const text = argsArray[at][0].map((glyph) => glyph?.unicode ?? "").join("");

        if (text !== "") {
          drawn.push(text);
        }
      } else if (name === "constructPath") {
        const paint = names.get(argsArray[at][0]);

        if (paint !== undefined && paint !== "endPath") {
          drawn.push(`/${paint}`);
        }
      } else if (name.startsWith("paint") && !name.startsWith("paintFormXObject")) {
        drawn.push(`/${name}`);
      } else if (name === "shadingFill") {
        drawn.push("/shadingFill");
      }
    }

    pages.push(drawn);
    page.cleanup();
  }

  return { pages };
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

async function annotations(document) {
  const listed = [];
  const number = (id) => (/^\d+R/.test(id ?? "") ? Number.parseInt(id, 10) : null);

  for (let page = 0; page < document.numPages; page++) {
    for (const annotation of await (await document.getPage(page + 1)).getAnnotations({ intent: "any" })) {
      listed.push({
        page,
        object: number(annotation.id),
        subtype: annotation.subtype ?? "",
        area: annotation.rect ?? null,
        flags: annotation.annotationFlags ?? 0,
        by: annotation.titleObj?.str ?? null,
        contents: annotation.contentsObj?.str ?? null,
        popup: number(annotation.popupRef),
        answers: number(annotation.inReplyTo),
        relation: annotation.replyType ?? "R",
        // What its editor opens a free text with.
        size: annotation.defaultAppearanceData?.fontSize ?? null,
        color: annotation.defaultAppearanceData ? [...annotation.defaultAppearanceData.fontColor] : null,
      });
    }
  }

  return { annotations: listed };
}

async function replies(document) {
  const notes = [];
  const number = (id) => (/^\d+R/.test(id ?? "") ? Number.parseInt(id, 10) : null);

  for (let page = 0; page < document.numPages; page++) {
    for (const annotation of await (await document.getPage(page + 1)).getAnnotations({ intent: "any" })) {
      if (annotation.subtype === "Text") {
        notes.push({
          page,
          object: number(annotation.id),
          text: annotation.contentsObj?.str ?? "",
          answers: number(annotation.inReplyTo),
          relation: annotation.replyType ?? null,
          state: annotation.state ?? null,
          model: annotation.stateModel ?? null,
        });
      }
    }
  }

  return { notes };
}

// What places a point of a page where its viewer shows it, unscaled.
async function shownOn(document, page) {
  const { width, height, transform } = (await document.getPage(page + 1)).getViewport({ scale: 1 });
  const along = ([a, c, e], x, y) => ((a !== 0 && x === null) || (c !== 0 && y === null) ? null : a * x + c * y + e);
  const [a, b, c, d, e, f] = transform;
  return { width, height, place: (x, y) => [along([a, c, e], x, y), along([b, d, f], x, y)] };
}

async function places(document) {
  const pages = [];
  const places = [];

  for (let page = 0; page < document.numPages; page++) {
    pages.push(await shownOn(document, page));
  }

  async function opens(what, destination) {
    const explicit = typeof destination === "string" ? await document.getDestination(destination) : destination;
    const page = await pageOf(document, explicit);

    if (page === null) {
      return;
    }

    const [, fit, ...operands] = explicit;
    const point = { XYZ: [operands[0], operands[1]], FitH: [null, operands[0]], FitV: [operands[0], null], FitR: [operands[0], operands[1]] }[fit.name];
    const [x, y] = pages[page].place(point?.[0] ?? null, point?.[1] ?? null);
    places.push({ what, page, x, y });
  }

  for (let page = 0; page < document.numPages; page++) {
    for (const annotation of await (await document.getPage(page + 1)).getAnnotations()) {
      if (annotation.subtype === "Link") {
        const [left, bottom, right, top] = annotation.rect;
        const [first, second] = [pages[page].place(left, bottom), pages[page].place(right, top)];
        places.push({ what: "link", page, x: Math.min(first[0], second[0]), y: Math.min(first[1], second[1]) });
        places.push({ what: "link", page, x: Math.max(first[0], second[0]), y: Math.max(first[1], second[1]) });
        await opens("link's target", annotation.dest);
      }
    }
  }

  const pending = [...((await document.getOutline()) ?? [])];

  while (pending.length > 0) {
    const item = pending.shift();
    await opens("bookmark's target", item.dest);
    pending.push(...item.items);
  }

  return { pages: pages.map(({ width, height }) => ({ width, height })), places };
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

async function links(document) {
  const pages = [];

  for (let index = 1; index <= document.numPages; index++) {
    const listed = [];

    for (const annotation of await (await document.getPage(index)).getAnnotations()) {
      if (annotation.subtype === "Link") {
        listed.push({
          page: annotation.dest == null ? null : await pageOf(document, annotation.dest),
          name: typeof annotation.dest === "string" ? annotation.dest : null,
          uri: annotation.unsafeUrl ?? annotation.url ?? null,
          quads: annotation.quadPoints ? Array.from(annotation.quadPoints) : null,
        });
      }
    }

    pages.push(listed);
  }

  return { pages };
}

async function drawn(document) {
  const page = await document.getPage(1);
  const viewport = page.getViewport({ scale: 1 });
  const hashes = [];

  for (const intent of ["display", "print"]) {
    const { canvas, context } = document.canvasFactory.create(Math.round(viewport.width), Math.round(viewport.height));
    await page.render({ canvas, canvasContext: context, viewport, intent, annotationMode: AnnotationMode.ENABLE }).promise;
    hashes.push(createHash("sha256").update(context.getImageData(0, 0, canvas.width, canvas.height).data).digest("hex"));
  }

  return { display: hashes[0], print: hashes[1] };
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

async function render(document, page, target, intent) {
  const drawn = await document.getPage(page + 1);
  const viewport = drawn.getViewport({ scale: 150 / 72 });
  const { canvas, context } = document.canvasFactory.create(Math.ceil(viewport.width), Math.ceil(viewport.height));
  await drawn.render({ canvas, canvasContext: context, viewport, intent, annotationMode: AnnotationMode.ENABLE }).promise;
  await writeFile(target, canvas.toBuffer("image/png"));
  return { width: canvas.width, height: canvas.height };
}

const [name, ...operands] = process.argv.slice(2);
const lines = name === "render" ? (await readFile(operands[0], "utf8")).split("\n").filter(Boolean).map((line) => line.split("\t")) : null;
const files = lines?.map(([file]) => file) ?? operands;
let asked = 0;
const command = lines ? (document) => render(document, Number(lines[asked][1]), lines[asked][2], lines[asked][3]) : commands[name];

if (command === undefined || files.length === 0) {
  process.stderr.write(`usage: pdfjs_referee.mjs <${Object.keys(commands).join("|")}> <file>... | render <list>\n`);
  process.exit(2);
}

for (const file of files) {
  let line;

  try {
    line = await answer(command, file);
  } catch (error) {
    line = { file, error: String(error?.message ?? error) };
  }

  asked++;
  process.stdout.write(`${JSON.stringify(line)}\n`);
}
