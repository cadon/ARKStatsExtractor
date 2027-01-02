// Browser functions that Blazor doesn't provide. Kept small, the logic is in C#.
let app;
const query = (rem) => matchMedia(`(min-width: ${rem * parseFloat(getComputedStyle(document.documentElement).fontSize)}px)`);

export function start(reference) {
  app = reference;
  addEventListener('resize', sendWidth);
  addEventListener('keydown', e => {
    if (e.altKey && !e.ctrlKey && e.key.toLowerCase() === 't') {
      const button = document.querySelector('.toast button');
      if (button) { e.preventDefault(); button.focus(); }
    }
    if (e.ctrlKey && !e.altKey && !e.shiftKey && e.key.toLowerCase() === 'f') {
      const search = document.getElementById('busca');
      if (search && !document.querySelector('dialog[open]')) { e.preventDefault(); search.focus(); search.select(); }
    }
  });
  addEventListener('input', e => e.target.dataset?.levels && keepLevels(e.target), true);
  addEventListener('keydown', e => e.target.dataset?.levels && moveBetweenRows(e));
  // files can be dropped anywhere
  addEventListener('dragover', e => e.preventDefault());
  addEventListener('drop', async e => {
    e.preventDefault();
    const files = [...e.dataTransfer.files].slice(0, 500);
    if (!files.length) return;
    const contents = await Promise.all(files.map(async f => f.size > 5e6 ? new Uint8Array() : new Uint8Array(await f.arrayBuffer())));
    app.invokeMethodAsync('OnFilesDropped', files.map(f => f.name), contents);
  });
  sendWidth();
}
/** Only digits and the first + are kept, e.g. 45+2. SplitLevels.Parse has the same rule. */
function keepLevels(input) {
  const clean = text => {
    const [wild, ...rest] = text.split('+');
    const digits = part => part.replace(/[^0-9]/g, '').slice(0, 3);
    return rest.length ? digits(wild) + '+' + digits(rest.join('')) : digits(wild);
  };
  const cleaned = clean(input.value);
  if (cleaned === input.value) return;
  const position = Math.min(clean(input.value.slice(0, input.selectionStart)).length, cleaned.length);
  input.value = cleaned;
  input.setSelectionRange(position, position);
}
/** Enter and the arrow keys go to the same stat of the next creature. */
function moveBetweenRows(e) {
  const step = e.key === 'ArrowDown' || (e.key === 'Enter' && !e.shiftKey) ? 1 : e.key === 'ArrowUp' || e.key === 'Enter' ? -1 : 0;
  if (!step || e.isComposing) return;
  e.preventDefault();
  const fields = [...document.querySelectorAll(`[data-levels="${e.target.dataset.levels}"]`)];
  const next = fields[fields.indexOf(e.target) + step];
  if (next) { next.focus(); next.select(); }
  else if (e.key === 'Enter') { e.target.blur(); e.target.focus(); }
}
let lastWidth;
function sendWidth() {
  const width = [query(75).matches, query(107.5).matches];
  if (String(width) === String(lastWidth)) return;
  lastWidth = width;
  app.invokeMethodAsync('OnWidthChanged', ...width);
}

const dark = matchMedia('(prefers-color-scheme: dark)');
let theme = 'System';
const applyTheme = () => document.documentElement.classList.toggle('dark', theme === 'Dark' || (theme === 'System' && dark.matches));
dark.addEventListener('change', applyTheme);
export function setAppearance(newTheme, size, accent, language) {
  theme = newTheme;
  applyTheme();
  document.documentElement.dataset.size = size;
  document.documentElement.dataset.accent = accent;
  document.documentElement.lang = language;
  if (app) sendWidth();
}
export const isDark = () => document.documentElement.classList.contains('dark');

/** Focuses the first existing element. Waits for the next frame, because it could just have been rendered. */
export function focus(...selectors) {
  requestAnimationFrame(() => {
    for (const selector of selectors) {
      const element = document.querySelector(selector);
      if (!element) continue;
      element.focus();
      element.scrollIntoView({ block: 'nearest' });
      return;
    }
  });
}
let started = false;
export function setTitle(title, isNewPage) {
  document.title = title;
  // the first page doesn't take the focus, so the keyboard starts at the link to the content
  if (isNewPage && started) {
    scrollTo(0, 0);
    document.querySelector('main h1')?.focus({ preventScroll: true });
  }
  started = true;
}

/** Element that had the focus before each dialog, by the id of the dialog. */
const openers = new Map();

export function openDialog(dialog, reference, id) {
  if (dialog.open) return;
  const active = document.activeElement;
  // a dialog that replaces another one returns to where the first one was opened
  const replaced = active?.closest('dialog')?.dataset.id;
  dialog.dataset.id = id;
  openers.set(id, replaced ? openers.get(replaced) : active);
  dialog.oncancel = e => { e.preventDefault(); reference.invokeMethodAsync('RequestClose'); };
  dialog.onclick = e => { if (e.target === dialog && dialog.hasAttribute('data-light-dismiss')) reference.invokeMethodAsync('RequestClose'); };
  dialog.showModal();
}
/** Returns the focus after a dialog was removed, except if something else has it already. */
export function closeDialog(id) {
  // the page is updated after this call
  if (document.querySelector(`dialog[data-id="${CSS.escape(id)}"]`)) return void requestAnimationFrame(() => closeDialog(id));
  const opener = openers.get(id);
  openers.delete(id);
  if (document.activeElement && document.activeElement !== document.body) return;
  const target = opener?.isConnected && opener !== document.body ? opener : document.querySelector('main h1');
  target?.focus();
}
export const hidePopover = id => document.getElementById(id)?.matches(':popover-open') && document.getElementById(id).hidePopover();

export const toastHeld = () => document.hidden || !!document.querySelector('.toasts:is(:hover, :focus-within)');

export async function renderSvg(svg, width, height) {
  const image = new Image(width, height);
  image.src = 'data:image/svg+xml,' + encodeURIComponent(svg);
  await image.decode();
  const canvas = Object.assign(document.createElement('canvas'), { width: width * 2, height: height * 2 });
  canvas.getContext('2d').drawImage(image, 0, 0, canvas.width, canvas.height);
  const blob = await new Promise(resolve => canvas.toBlob(resolve, 'image/png'));
  return new Uint8Array(await blob.arrayBuffer());
}

/** Reads the picture of a species and its mask. */
async function loadCreature(picture, mask, maxSize = Infinity) {
  const load = bytes => bytes && createImageBitmap(new Blob([bytes], { type: 'image/png' }));
  const [base, regions] = await Promise.all([load(picture), load(mask)]);
  const scale = Math.min(1, maxSize / Math.max(base.width, base.height));
  const width = Math.round(base.width * scale), height = Math.round(base.height * scale);
  const read = image => {
    const context = new OffscreenCanvas(width, height).getContext('2d', { willReadFrequently: true });
    context.imageSmoothingQuality = 'high';
    context.drawImage(image, 0, 0, width, height);
    return context.getImageData(0, 0, width, height);
  };
  return { width, height, pixels: read(base), mask: regions && read(regions) };
}

/** Colors the picture of a species. The channels of the mask tell the region of a pixel. Same method ("grain merge") as in the original application. */
function colorCreature(image, colors) {
  const pixels = new ImageData(new Uint8ClampedArray(image.pixels.data), image.width, image.height);
  if (image.mask) {
    const d = pixels.data, m = image.mask.data;
    const used = colors.map((c, i) => [i, c]).filter(([, c]) => c);
    for (let i = 0; i < d.length; i += 4) {
      if (!d[i + 3]) continue;
      const r = m[i], g = m[i + 1], b = m[i + 2];
      const weights = [r - g - b, g - r - b, b - r - g, Math.min(g, b), Math.min(r, g), Math.min(r, b)];
      for (const [region, color] of used) {
        const weight = weights[region] / 255;
        if (weight <= 0) continue;
        for (let c = 0; c < 3; c++) {
          const mixed = Math.min(255, Math.max(0, d[i + c] + color[c] - 128));
          d[i + c] = Math.trunc(weight * mixed + (1 - weight) * d[i + c]);
        }
      }
    }
  }
  return pixels;
}

/** Small pictures for lists, by their key. */
const thumbnails = new Map();
const thumbnailSize = 128;

export async function addThumbnail(key, picture, mask) {
  thumbnails.set(key, await loadCreature(picture, mask, thumbnailSize));
}

export function drawThumbnail(canvas, key, colors) {
  const image = thumbnails.get(key);
  if (!image || !canvas) return;
  Object.assign(canvas, { width: image.width, height: image.height });
  canvas.getContext('2d').putImageData(colorCreature(image, colors), 0, 0);
}

export async function drawCreature(canvas, picture, mask, colors) {
  if (!canvas) return;
  const image = await loadCreature(picture, mask);
  const { width, height } = image;
  const colored = new OffscreenCanvas(width, height);
  colored.getContext('2d').putImageData(colorCreature(image, colors), 0, 0);
  Object.assign(canvas, { width, height });
  const target = canvas.getContext('2d');
  // shadow on the ground
  target.save();
  target.translate(width / 2, height * .776);
  target.scale(1, height * .15 / (width / 2));
  const shadow = target.createRadialGradient(0, 0, 0, 0, 0, width / 2);
  for (const [at, alpha] of [[0, 60], [.4, 40], [.9, 6], [1, 0]]) shadow.addColorStop(at, `rgb(0 0 0 / ${alpha / 255})`);
  target.fillStyle = shadow;
  target.fillRect(-width / 2, -width / 2, width, width);
  target.restore();
  target.drawImage(colored, 0, 0);
}

/** Plays an audio file. Returns false if the format is not supported. */
export async function play(file) {
  const url = URL.createObjectURL(new Blob([file]));
  const audio = new Audio(url);
  audio.addEventListener('ended', () => URL.revokeObjectURL(url));
  try {
    await audio.play();
    return true;
  } catch {
    URL.revokeObjectURL(url);
    return false;
  }
}

export function beep(good = true) {
  const audio = new AudioContext();
  for (const [at, frequency] of good ? [[0, 660], [.22, 880]] : [[0, 440], [.22, 294]]) {
    const oscillator = audio.createOscillator(), volume = audio.createGain();
    oscillator.frequency.value = frequency;
    volume.gain.setValueAtTime(.15, audio.currentTime + at);
    volume.gain.exponentialRampToValueAtTime(.001, audio.currentTime + at + .2);
    oscillator.connect(volume).connect(audio.destination);
    oscillator.start(audio.currentTime + at);
    oscillator.stop(audio.currentTime + at + .2);
  }
  setTimeout(() => audio.close(), 800);
}
