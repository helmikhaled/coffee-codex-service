// Checks the ArchiMate model and draws every view in it as an SVG.
//
//   node tools/architecture/draw.mjs          checks and draws
//   node tools/architecture/draw.mjs --check  only checks, also that the pictures are up to date
//
// The model is an Open Group exchange file, so Archi and other ArchiMate tools can open and change it.
import { existsSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const folder = fileURLToPath(new URL('../../docs/architecture/', import.meta.url));
const file = 'coffee-codex.archimate.xml';
const onlyCheck = process.argv.includes('--check');

// ---- Reading the model ----

const entities = { amp: '&', lt: '<', gt: '>', quot: '"', apos: "'" };
const decode = (text) =>
  text.replace(/&(#x?[\da-f]+|\w+);/gi, (all, name) =>
    name[0] === '#'
      ? String.fromCodePoint(name[1].toLowerCase() === 'x' ? parseInt(name.slice(2), 16) : Number(name.slice(1)))
      : (entities[name] ?? all),
  );

/** Reads the simple XML of the exchange format: elements, attributes and text. */
function parse(xml) {
  const root = { tag: '', attributes: {}, children: [], text: '' };
  const open = [root];
  const pattern = /<!--[\s\S]*?-->|<\?[\s\S]*?\?>|<(\/?)([\w:.-]+)((?:\s+[\w:.-]+\s*=\s*(?:"[^"]*"|'[^']*'))*)\s*(\/?)>|([^<]+)/g;
  for (const [, isEnd, tag, attributes, isEmpty, text] of xml.matchAll(pattern)) {
    if (text !== undefined) {
      open.at(-1).text += decode(text);
    } else if (isEnd) {
      open.pop();
    } else if (tag) {
      const node = { tag: tag.replace(/^.*:/, ''), attributes: {}, children: [], text: '' };
      for (const [, name, double, single] of attributes.matchAll(/([\w:.-]+)\s*=\s*(?:"([^"]*)"|'([^']*)')/g)) {
        node.attributes[name.replace(/^xsi:/, '')] = decode(double ?? single);
      }
      open.at(-1).children.push(node);
      if (!isEmpty) {
        open.push(node);
      }
    }
  }
  return root.children[0];
}

const all = (node, tag) => node?.children.filter((child) => child.tag === tag) ?? [];
const first = (node, tag) => all(node, tag)[0];
const textOf = (node, tag) => first(node, tag)?.text.trim().replace(/\s+/g, ' ') ?? '';

const model = parse(readFileSync(join(folder, file), 'utf8'));
const elements = new Map(
  all(first(model, 'elements'), 'element').map((element) => [
    element.attributes.identifier,
    { type: element.attributes.type, name: textOf(element, 'name') },
  ]),
);
const relationships = new Map(
  all(first(model, 'relationships'), 'relationship').map(({ attributes, ...node }) => [
    attributes.identifier,
    { ...attributes, name: textOf(node, 'name') },
  ]),
);

function readNode(node, parent) {
  const { identifier, elementRef, type, x, y, w, h } = node.attributes;
  const fill = first(first(node, 'style'), 'fillColor')?.attributes;
  const read = {
    identifier,
    elementRef,
    type,
    parent,
    x: Number(x),
    y: Number(y),
    w: Number(w),
    h: Number(h),
    label: textOf(node, 'label'),
    fill: fill ? `rgb(${fill.r},${fill.g},${fill.b})` : '#fff',
  };
  return [read, ...all(node, 'node').flatMap((child) => readNode(child, read))];
}

const views = all(first(first(model, 'views'), 'diagrams'), 'view').map((view) => ({
  id: view.attributes.identifier,
  name: textOf(view, 'name'),
  documentation: textOf(view, 'documentation'),
  nodes: all(view, 'node').flatMap((node) => readNode(node)),
  connections: all(view, 'connection').map((connection) => ({
    ...connection.attributes,
    bends: all(connection, 'bendpoint').map(({ attributes }) => ({ x: Number(attributes.x), y: Number(attributes.y) })),
  })),
}));

// ---- Checking it ----

const motivation = ['Stakeholder', 'Driver', 'Goal', 'Principle', 'Requirement', 'Constraint'];
const migration = ['WorkPackage', 'Plateau', 'Gap'];
const aspects = {
  passive: ['BusinessObject', 'DataObject', 'Artifact'],
  active: ['BusinessActor', 'BusinessRole', 'ApplicationComponent', 'Node', 'Device', 'SystemSoftware'],
  service: ['BusinessService', 'ApplicationService', 'TechnologyService'],
  internal: ['BusinessProcess', 'ApplicationProcess', 'TechnologyProcess'],
  event: ['BusinessEvent', 'ApplicationEvent', 'TechnologyEvent'],
};
const aspectOf = (type) => Object.keys(aspects).find((aspect) => aspects[aspect].includes(type));
const layerOf = (type) =>
  type.startsWith('Business') ? 3 : type.startsWith('Application') || type === 'DataObject' ? 2 : aspectOf(type) ? 1 : 0;
const isOneOf = (value, ...values) => values.includes(value);
const isNode = (type) => isOneOf(type, 'Node', 'Device', 'SystemSoftware');

/** The part of the ArchiMate 3.1 rules that this model needs. Stricter than the standard, which also allows derived ones. */
function isAllowed(relationship, from, to) {
  const [source, target] = [aspectOf(from), aspectOf(to)];
  const isSameLayer = layerOf(from) === layerOf(to);
  const acts = (aspect) => isOneOf(aspect, 'internal', 'event', 'service');
  switch (relationship) {
    case 'Association':
      return true;
    case 'Specialization':
      return from === to;
    case 'Composition':
    case 'Aggregation':
      return (
        from === to ||
        (isNode(from) && isNode(to)) ||
        (relationship === 'Aggregation' && isOneOf(from, 'Location', 'Plateau') && Boolean(target))
      );
    case 'Assignment':
      return (
        (source === 'active' && isSameLayer && isOneOf(target, 'internal', 'service', 'event')) ||
        (from === 'BusinessActor' && to === 'BusinessRole') ||
        (isNode(from) && (to === 'Artifact' || isNode(to)))
      );
    case 'Realization':
      return (
        (target === 'service' && isSameLayer && isOneOf(source, 'internal', 'active')) ||
        (from === 'DataObject' && to === 'BusinessObject') ||
        (from === 'Artifact' && isOneOf(to, 'DataObject', 'ApplicationComponent', 'SystemSoftware')) ||
        (isOneOf(from, 'Requirement', 'Constraint') && isOneOf(to, 'Principle', 'Goal')) ||
        (from === 'Principle' && to === 'Goal')
      );
    case 'Serving':
      return (
        layerOf(from) > 0 &&
        layerOf(from) <= layerOf(to) &&
        isOneOf(source, 'active', 'internal', 'service') &&
        isOneOf(target, 'active', 'internal', 'service')
      );
    case 'Access':
      return isOneOf(source, 'active', 'internal', 'service', 'event') && target === 'passive';
    case 'Influence':
      return motivation.includes(to);
    case 'Triggering':
      return (acts(source) && acts(target)) || (from === to && isOneOf(from, 'WorkPackage', 'Plateau'));
    case 'Flow':
      return (acts(source) && acts(target)) || (source === 'active' && target === 'active');
    default:
      return false;
  }
}

const problems = [];
const known = new Set();
function claim(id) {
  if (!/^[A-Za-z_][\w.-]*$/.test(id ?? '')) {
    problems.push(`"${id}" is not a valid identifier.`);
  } else if (known.has(id)) {
    problems.push(`${id} is used twice.`);
  }
  known.add(id);
}

for (const [id, { type, name }] of elements) {
  claim(id);
  if (!aspectOf(type) && !motivation.includes(type) && !migration.includes(type) && type !== 'Location') {
    problems.push(`${id} is a ${type}, which this script cannot check yet.`);
  }
  if (!name) {
    problems.push(`${id} has no name.`);
  }
  if (!views.some((view) => view.nodes.some((node) => node.elementRef === id))) {
    problems.push(`${id} is in no view.`);
  }
}
for (const [id, { type, source, target }] of relationships) {
  claim(id);
  const [from, to] = [elements.get(source), elements.get(target)];
  if (!from || !to) {
    problems.push(`${id} leads to an element that does not exist.`);
  } else if (!isAllowed(type, from.type, to.type)) {
    problems.push(`${id}: ${type} from ${from.type} to ${to.type} is not allowed.`);
  }
}
for (const view of views) {
  claim(view.id);
  const nodes = new Map(view.nodes.map((node) => [node.identifier, node]));
  for (const node of view.nodes) {
    claim(node.identifier);
    if (node.type === 'Element' && !elements.has(node.elementRef)) {
      problems.push(`${view.name}: ${node.identifier} shows an element that does not exist.`);
    }
    const { parent } = node;
    const isInside =
      !parent ||
      (node.x >= parent.x && node.y >= parent.y && node.x + node.w <= parent.x + parent.w && node.y + node.h <= parent.y + parent.h);
    // Putting one box in another says that they belong together, so the model has to say so as well.
    const isPart =
      !parent ||
      [...relationships.values()].some(
        ({ type, source, target }) =>
          source === parent.elementRef && target === node.elementRef && isOneOf(type, 'Composition', 'Aggregation', 'Assignment'),
      );
    if (!isInside || !isPart) {
      problems.push(`${view.name}: ${node.identifier} is in ${parent.identifier}, but ${isInside ? 'not part of it' : 'sticks out'}.`);
    }
    for (const other of view.nodes) {
      const isApart =
        node.x + node.w <= other.x || other.x + other.w <= node.x || node.y + node.h <= other.y || other.y + other.h <= node.y;
      if (other !== node && other.parent === parent && !isApart) {
        problems.push(`${view.name}: ${node.identifier} overlaps ${other.identifier}.`);
      }
    }
  }
  for (const { identifier, relationshipRef, source, target } of view.connections) {
    claim(identifier);
    const relationship = relationships.get(relationshipRef);
    if (
      !relationship ||
      nodes.get(source)?.elementRef !== relationship.source ||
      nodes.get(target)?.elementRef !== relationship.target
    ) {
      problems.push(`${view.name}: ${identifier} does not match its relationship.`);
    }
  }
}

// ---- Drawing it ----

const escape = (text) => text.replace(/[&<>"]/g, (letter) => `&#${letter.charCodeAt(0)};`);
const round = (number) => Math.round(number * 10) / 10;
const widthOf = (text, size) =>
  [...text].reduce((sum, letter) => sum + (/[iljtfrI.,:'()| ]/.test(letter) ? 0.32 : /[mwMW]/.test(letter) ? 0.88 : 0.56), 0) * size;

function wrap(text, width, size) {
  const lines = [''];
  for (const word of text.split(' ')) {
    const longer = `${lines.at(-1)} ${word}`.trim();
    if (lines.at(-1) && widthOf(longer, size) > width) {
      lines.push(word);
    } else {
      lines[lines.length - 1] = longer;
    }
  }
  return lines;
}

const writeLines = (lines, x, y, { size = 12, anchor = 'middle', weight = 400 } = {}) =>
  `<text x="${round(x)}" y="${round(y)}" font-size="${size}" font-weight="${weight}" text-anchor="${anchor}">${lines
    .map((line, index) => `<tspan x="${round(x)}" dy="${index ? size * 1.25 : 0}">${escape(line)}</tspan>`)
    .join('')}</text>`;

/** The small sign in the corner of each box, in a square of 14 by 14. */
const processSign = '<path d="M1 5h7V2l5 5-5 5V9H1z"/>';
const serviceSign = '<rect x="0.5" y="3" width="13" height="8" rx="4"/>';
const objectSign = '<path d="M1 2.500h12v9H1zM1 5.500h12"/>';
const roleSign = '<path d="M3 3.500h8M3 10.500h8M3 3.500a2 3.500 0 0 0 0 7"/><ellipse cx="11" cy="7" rx="2" ry="3.500"/>';
const signs = {
  Stakeholder: roleSign,
  BusinessRole: roleSign,
  Driver: '<circle cx="7" cy="7" r="5"/><path d="M7 0.500v13M0.500 7h13M2.400 2.400l9.200 9.200M11.600 2.400l-9.200 9.200"/>',
  Goal: '<circle cx="7" cy="7" r="6"/><circle cx="7" cy="7" r="3.500"/><circle cx="7" cy="7" r="1" fill="#333"/>',
  Principle: '<path d="M2 1h10v12H2zM7 3.500v4.500M7 10v1"/>',
  Requirement: '<path d="M4 3h9l-3 8H1z"/>',
  Constraint: '<path d="M4 3h9l-3 8H1zM6.500 3l-3 8"/>',
  BusinessProcess: processSign,
  ApplicationProcess: processSign,
  TechnologyProcess: processSign,
  BusinessService: serviceSign,
  ApplicationService: serviceSign,
  TechnologyService: serviceSign,
  TechnologyEvent: '<path d="M1 3h8a4 4 0 0 1 0 8H1l3-4z"/>',
  BusinessObject: objectSign,
  DataObject: objectSign,
  ApplicationComponent: '<path d="M4 1h9v12H4V10.500M4 7.500V6M4 3V1"/><path d="M1.500 3h5v3h-5zM1.500 7.500h5v3h-5z"/>',
  Node: '<path d="M1 4h9v9H1zM1 4l3-3h9l-3 3M13 1v9l-3 3"/>',
  Device: '<path d="M2 2h10v7H2zM3 9l-2 3h12l-2-3"/>',
  SystemSoftware: '<circle cx="6" cy="8" r="5"/><path d="M5 3.200A5 5 0 1 1 10.800 9"/>',
  Artifact: '<path d="M2 1h7l3 3v9H2zM9 1v3h3"/>',
  Location: '<path d="M7 13C4 9 3 7 3 5a4 4 0 0 1 8 0c0 2-1 4-4 8z"/>',
  Plateau: '<path d="M4 3h9M2.500 7h9M1 11h9" stroke-width="2"/>',
  Gap: '<circle cx="7" cy="7" r="4.500"/><path d="M0.500 5.500h13M0.500 8.500h13"/>',
  WorkPackage: '<path d="M3 11h8M8.500 8.500l2.500 2.500-2.500 2.500M4 11a4.500 4.500 0 1 1 5-1"/>',
};

function drawNode(node, isParent) {
  const { x, y, w, h, fill } = node;
  if (node.type === 'Label') {
    const lines = wrap(node.label, w - 20, 11.5);
    return `<g font-style="italic"><path d="M${x} ${y}v${h}" stroke="#b9b9b9" stroke-width="3"/>${writeLines(lines, x + 12, y + h / 2 + 4 - (lines.length - 1) * 7.2, { size: 11.5, anchor: 'start' })}</g>`;
  }
  const { type, name } = elements.get(node.elementRef);
  const cut = 8;
  const outline = motivation.includes(type)
    ? `<path d="M${x + cut} ${y}h${w - 2 * cut}l${cut} ${cut}v${h - 2 * cut}l-${cut} ${cut}h-${w - 2 * cut}l-${cut} -${cut}v-${h - 2 * cut}z" fill="${fill}"/>`
    : `<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="${isOneOf(aspectOf(type), 'internal', 'event', 'service') ? 10 : 0}" fill="${fill}"${type === 'Location' ? ' fill-opacity="0.35"' : ''}/>`;
  // Leaves the corner of the sign free on both sides, so that the text stays in the middle.
  const lines = wrap(name, w - (isParent || h < 50 ? 50 : 28), 12);
  const top = isParent ? y + 22 : y + h / 2 + 4 - (lines.length - 1) * 7.5 + (lines.length > 2 || h < 50 ? 0 : 2);
  return `<g stroke="#5c5c5c">${outline}<g transform="translate(${x + w - 19} ${y + 5})" fill="none" stroke="#333">${signs[type]}</g></g>${writeLines(lines, x + w / 2, top, { weight: isParent ? 600 : 400 })}`;
}

const middle = ({ x, y, w, h }) => ({ x: x + w / 2, y: y + h / 2 });

/** Where a line that comes from a point meets the box: straight when it can, otherwise toward the middle. */
function meet(box, point) {
  const { x, y, w, h } = box;
  if (point.x >= x && point.x <= x + w) {
    return { x: point.x, y: point.y < y ? y : y + h };
  }
  if (point.y >= y && point.y <= y + h) {
    return { x: point.x < x ? x : x + w, y: point.y };
  }
  const center = middle(box);
  const [dx, dy] = [point.x - center.x, point.y - center.y];
  const share = Math.min(w / 2 / Math.abs(dx || 1e-9), h / 2 / Math.abs(dy || 1e-9));
  return { x: center.x + dx * share, y: center.y + dy * share };
}

function route(from, to, bends) {
  if (bends.length) {
    return [meet(from, bends[0]), ...bends, meet(to, bends.at(-1))];
  }
  const shared = (start, size) => {
    const low = Math.max(from[start], to[start]);
    const high = Math.min(from[start] + from[size], to[start] + to[size]);
    return high - low > 8 ? (low + high) / 2 : undefined;
  };
  const x = shared('x', 'w');
  const y = shared('y', 'h');
  if (x !== undefined) {
    return [meet(from, { x, y: middle(to).y }), meet(to, { x, y: middle(from).y })];
  }
  if (y !== undefined) {
    return [meet(from, { x: middle(to).x, y }), meet(to, { x: middle(from).x, y })];
  }
  return [meet(from, middle(to)), meet(to, middle(from))];
}

const looks = {
  Composition: { start: 'diamond' },
  Aggregation: { start: 'open-diamond' },
  Assignment: { start: 'dot', end: 'filled' },
  Realization: { end: 'triangle', dash: '2 3' },
  Serving: { end: 'arrow' },
  Access: { dash: '2 3' },
  Influence: { end: 'arrow', dash: '7 4' },
  Triggering: { end: 'filled' },
  Flow: { end: 'filled', dash: '7 4' },
  Specialization: { end: 'triangle' },
  Association: {},
};

function drawConnection(view, connection) {
  const { type, accessType, name } = relationships.get(connection.relationshipRef);
  const find = (id) => view.nodes.find((node) => node.identifier === id);
  const points = route(find(connection.source), find(connection.target), connection.bends);
  const look = { ...looks[type] };
  if (type === 'Access') {
    look.start = isOneOf(accessType, 'Read', 'ReadWrite') ? 'arrow' : undefined;
    look.end = isOneOf(accessType, 'Write', 'ReadWrite') ? 'arrow' : undefined;
  }
  const line = `<path d="M${points.map(({ x, y }) => `${round(x)} ${round(y)}`).join('L')}"${look.dash ? ` stroke-dasharray="${look.dash}"` : ''}${look.start ? ` marker-start="url(#${look.start})"` : ''}${look.end ? ` marker-end="url(#${look.end})"` : ''}/>`;
  if (!name) {
    return { line, label: '' };
  }
  // On the longest part of the line.
  const parts = points.slice(1).map((point, index) => [points[index], point]);
  const length = ([a, b]) => Math.hypot(a.x - b.x, a.y - b.y);
  const [a, b] = parts.reduce((longest, part) => (length(part) > length(longest) ? part : longest));
  const isFlat = Math.abs(a.y - b.y) < 1;
  const lines = wrap(name, isFlat ? Math.max(length([a, b]) - 34, 60) : 130, 11);
  const [x, y] = [(a.x + b.x) / 2, (a.y + b.y) / 2];
  const width = Math.max(...lines.map((text) => widthOf(text, 11))) + 8;
  const height = lines.length * 13.75 + 2;
  return {
    line,
    label: `<rect x="${round(x - width / 2)}" y="${round(y - height / 2)}" width="${round(width)}" height="${round(height)}" fill="#fff"/>${writeLines(lines, x, y + 4 - (lines.length - 1) * 6.9, { size: 11 })}`,
  };
}

const marker = (id, content, at, size = 12) =>
  `<marker id="${id}" viewBox="0 0 12 12" refX="${at}" refY="6" markerWidth="${size}" markerHeight="${size}" markerUnits="userSpaceOnUse" orient="auto-start-reverse">${content}</marker>`;
const markers = `<defs>${[
  marker('arrow', '<path d="M3 2l8 4-8 4" fill="none" stroke="#444"/>', 11),
  marker('filled', '<path d="M2 2l9 4-9 4z" fill="#444"/>', 11),
  marker('triangle', '<path d="M1 1l10 5-10 5z" fill="#fff" stroke="#444"/>', 11),
  marker('dot', '<circle cx="8" cy="6" r="3" fill="#444"/>', 11),
  marker('diamond', '<path d="M0 6l5.500-3.500L11 6 5.500 9.500z" fill="#444"/>', 11),
  marker('open-diamond', '<path d="M0.500 6l5-3.200L11 6 5.500 9.200z" fill="#fff" stroke="#444"/>', 11),
].join('')}</defs>`;

function draw(view) {
  const points = view.connections.flatMap(({ bends }) => bends);
  const width = Math.max(...view.nodes.map(({ x, w }) => x + w), ...points.map(({ x }) => x)) + 30;
  const height = Math.max(...view.nodes.map(({ y, h }) => y + h), ...points.map(({ y }) => y)) + 30;
  const parents = new Set(view.nodes.map(({ parent }) => parent));
  const connections = view.connections.map((connection) => drawConnection(view, connection));
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${width} ${height}" width="${width}" height="${height}" role="img" aria-labelledby="title description" font-family="'Segoe UI', Helvetica, Arial, sans-serif" fill="#222">
<title id="title">${escape(view.name)}</title>
<desc id="description">${escape(view.documentation)}</desc>
${markers}
<rect width="${width}" height="${height}" fill="#fff"/>
${view.nodes.map((node) => drawNode(node, parents.has(node))).join('\n')}
<g fill="none" stroke="#444" stroke-linejoin="round">
${connections.map(({ line }) => line).join('\n')}
</g>
${connections.map(({ label }) => label).filter(Boolean).join('\n')}
</svg>
`;
}

if (problems.length === 0) {
  const pictures = new Map(views.map((view) => [`${view.id.replace(/^view-/, '')}.svg`, draw(view)]));
  const old = readdirSync(folder).filter((name) => name.endsWith('.svg') && !pictures.has(name));
  if (onlyCheck) {
    for (const [name, picture] of pictures) {
      const path = join(folder, name);
      if (!existsSync(path) || readFileSync(path, 'utf8').replaceAll('\r\n', '\n') !== picture) {
        problems.push(`${name} is out of date. Run: node tools/architecture/draw.mjs`);
      }
    }
    problems.push(...old.map((name) => `${name} belongs to no view.`));
  } else {
    pictures.forEach((picture, name) => writeFileSync(join(folder, name), picture));
    old.forEach((name) => rmSync(join(folder, name)));
  }
}

if (problems.length) {
  console.error(problems.join('\n'));
  process.exit(1);
}
console.log(`${elements.size} elements, ${relationships.size} relationships and ${views.length} views are fine.`);
