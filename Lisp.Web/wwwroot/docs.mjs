function headingId(text, usedIds) {
  const base = text.replace(/[`*_~]/g, "").replace(/[^a-z0-9 _-]/gi, "").trim().replace(/ /g, "-").toLowerCase() || "section";
  const count = usedIds.get(base) ?? 0;
  usedIds.set(base, count + 1);
  return count ? `${base}-${count}` : base;
}

function decodeFragment(fragment) {
  try {
    return decodeURIComponent(fragment);
  } catch {
    return fragment;
  }
}

function configureLink(anchor, href, allowedDocuments) {
  const localDocument = /^(?:\.\/)?([a-z0-9-]+)\.md(?:#([^#]+))?$/i.exec(href);
  if (localDocument && allowedDocuments.has(localDocument[1])) {
    anchor.href = "#";
    anchor.dataset.document = localDocument[1];
    if (localDocument[2]) anchor.dataset.anchor = decodeFragment(localDocument[2]);
    return true;
  }

  if (href.startsWith("#")) {
    anchor.href = href;
    anchor.dataset.anchor = decodeFragment(href.slice(1));
    return true;
  }

  try {
    const url = new URL(href);
    if (url.protocol === "http:" || url.protocol === "https:") {
      anchor.href = url.href;
      anchor.target = "_blank";
      anchor.rel = "noopener noreferrer";
      return true;
    }
  } catch {
    return false;
  }

  return false;
}

function appendInline(parent, text, allowedDocuments) {
  const pattern = /`([^`]+)`|\[([^\]]+)\]\(([^)]+)\)|\*\*([^*]+)\*\*|__([^_]+)__|\*([^*]+)\*|_([^_]+)_/g;
  let position = 0;
  for (const match of text.matchAll(pattern)) {
    parent.append(document.createTextNode(text.slice(position, match.index)));
    let node;
    if (match[1] !== undefined) {
      node = document.createElement("code");
      node.textContent = match[1];
    } else if (match[2] !== undefined) {
      node = document.createElement("a");
      node.textContent = match[2];
      if (!configureLink(node, match[3].trim(), allowedDocuments)) {
        parent.append(document.createTextNode(match[0]));
        position = match.index + match[0].length;
        continue;
      }
    } else {
      node = document.createElement(match[4] !== undefined || match[5] !== undefined ? "strong" : "em");
      node.textContent = match[4] ?? match[5] ?? match[6] ?? match[7];
    }
    parent.append(node);
    position = match.index + match[0].length;
  }
  parent.append(document.createTextNode(text.slice(position)));
}

function tableCells(line) {
  return line.trim().replace(/^\||\|$/g, "").split("|").map(cell => cell.trim());
}

function isTableDivider(line) {
  const cells = tableCells(line);
  return cells.length > 0 && cells.every(cell => /^:?-{3,}:?$/.test(cell));
}

function isListItem(line) {
  return /^\s*(?:[-*+]\s+|\d+\.\s+)/.test(line);
}

function startsBlock(lines, index) {
  const line = lines[index];
  return /^\s*#{1,6}\s+/.test(line)
    || /^\s*```/.test(line)
    || /^\s*>/.test(line)
    || /^\s*(?:[-*+]\s+|\d+\.\s+)/.test(line)
    || /^\s*(?:-{3,}|_{3,}|\*{3,})\s*$/.test(line)
    || (line.includes("|") && index + 1 < lines.length && isTableDivider(lines[index + 1]));
}

export function renderMarkdown(markdown, allowedDocuments = new Set()) {
  const fragment = document.createDocumentFragment();
  const lines = markdown.replace(/\r\n?/g, "\n").split("\n");
  const usedIds = new Map();
  let index = 0;

  while (index < lines.length) {
    const line = lines[index];
    if (!line.trim()) {
      index++;
      continue;
    }

    const fence = /^\s*```([a-z0-9_-]*)\s*$/i.exec(line);
    if (fence) {
      const codeLines = [];
      index++;
      while (index < lines.length && !/^\s*```\s*$/.test(lines[index])) codeLines.push(lines[index++]);
      if (index < lines.length) index++;
      const pre = document.createElement("pre");
      const code = document.createElement("code");
      if (fence[1]) code.className = `language-${fence[1]}`;
      code.textContent = codeLines.join("\n");
      pre.append(code);
      fragment.append(pre);
      continue;
    }

    const heading = /^\s*(#{1,6})\s+(.+?)\s*#*\s*$/.exec(line);
    if (heading) {
      const element = document.createElement(`h${heading[1].length}`);
      element.id = headingId(heading[2], usedIds);
      appendInline(element, heading[2], allowedDocuments);
      fragment.append(element);
      index++;
      continue;
    }

    if (/^\s*(?:-{3,}|_{3,}|\*{3,})\s*$/.test(line)) {
      fragment.append(document.createElement("hr"));
      index++;
      continue;
    }

    if (line.includes("|") && index + 1 < lines.length && isTableDivider(lines[index + 1])) {
      const table = document.createElement("table");
      const head = document.createElement("thead");
      const headerRow = document.createElement("tr");
      for (const cell of tableCells(line)) {
        const th = document.createElement("th");
        appendInline(th, cell, allowedDocuments);
        headerRow.append(th);
      }
      head.append(headerRow);
      table.append(head);
      index += 2;
      const body = document.createElement("tbody");
      while (index < lines.length && lines[index].includes("|") && lines[index].trim()) {
        const row = document.createElement("tr");
        for (const cell of tableCells(lines[index++])) {
          const td = document.createElement("td");
          appendInline(td, cell, allowedDocuments);
          row.append(td);
        }
        body.append(row);
      }
      table.append(body);
      fragment.append(table);
      continue;
    }

    if (isListItem(line)) {
      const ordered = /^\s*\d+\.\s+/.test(line);
      const list = document.createElement(ordered ? "ol" : "ul");
      while (index < lines.length && isListItem(lines[index]) && /^\s*\d+\.\s+/.test(lines[index]) === ordered) {
        const item = document.createElement("li");
        appendInline(item, lines[index].replace(/^\s*(?:[-*+]\s+|\d+\.\s+)/, ""), allowedDocuments);
        list.append(item);
        index++;
      }
      fragment.append(list);
      continue;
    }

    if (/^\s*>/.test(line)) {
      const quote = document.createElement("blockquote");
      const paragraph = document.createElement("p");
      const content = [];
      while (index < lines.length && /^\s*>/.test(lines[index])) {
        content.push(lines[index++].replace(/^\s*>\s?/, ""));
      }
      appendInline(paragraph, content.join(" "), allowedDocuments);
      quote.append(paragraph);
      fragment.append(quote);
      continue;
    }

    const paragraphLines = [line];
    index++;
    while (index < lines.length && lines[index].trim() && !startsBlock(lines, index)) {
      paragraphLines.push(lines[index++]);
    }
    const paragraph = document.createElement("p");
    appendInline(paragraph, paragraphLines.join(" "), allowedDocuments);
    fragment.append(paragraph);
  }

  return fragment;
}
