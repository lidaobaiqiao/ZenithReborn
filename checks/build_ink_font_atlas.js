// 离线烘焙字形图集：把任意 TTF 字体的指定字符画成一张 PNG 图集 + 度量文件。
// 运行时不依赖游戏字体，也不依赖任何原生库；逐字贴图由 SoulInkFont.cs 完成。
//
// 用法：node checks/build_ink_font_atlas.js <字体文件> <输出名> <烘焙字号px> <字符集文件> [字重]
//   输出到 ZenithReborn/Assets/UI/Ink/<输出名>.png 与 .bin
// 依赖 fontkit（纯 JS 字体解析库，MIT）；位置由环境变量 FONTKIT_DIR 指定。
const fs = require('fs');
const path = require('path');
const zlib = require('zlib');

const [fontPath, outName, bakePxText, charsetPath, weightText] = process.argv.slice(2);
if (!fontPath || !outName || !bakePxText || !charsetPath) {
  console.error('用法：node checks/build_ink_font_atlas.js <字体文件> <输出名> <烘焙字号px> <字符集文件> [字重]');
  process.exit(2);
}
const fontkit = require(require.resolve('fontkit', { paths: [process.env.FONTKIT_DIR || path.join(require('os').tmpdir(), 'zr-fontkit')] }));
const bakePx = Number(bakePxText);
const SS = 4; // 每个像素在纵向上再切 4 层采样，得到抗锯齿的覆盖率
const PAD = 1;

let font = fontkit.openSync(fontPath);
if (weightText) font = font.getVariation({ wght: Number(weightText) });
const scale = bakePx / font.unitsPerEm;
const chars = [...new Set(fs.readFileSync(charsetPath, 'utf8'))].filter((c) => c.trim() !== '');
const missing = chars.filter((ch) => !font.hasGlyphForCodePoint(ch.codePointAt(0)));
if (missing.length) throw new Error(`${outName} 源字体缺字：${missing.join(' ')}`);

// 取字形轮廓：折线顶点（字体单位，y 向上）与前进宽度
function outline(ch) {
  const run = font.layout(ch);
  const contours = [];
  let cur = null;
  const cubic = (a, b, c, d) => {
    for (let i = 1; i <= 12; i++) {
      const t = i / 12, u = 1 - t;
      cur.push([u * u * u * a[0] + 3 * u * u * t * b[0] + 3 * u * t * t * c[0] + t * t * t * d[0],
        u * u * u * a[1] + 3 * u * u * t * b[1] + 3 * u * t * t * c[1] + t * t * t * d[1]]);
    }
  };
  for (const cmd of run.glyphs[0].path.commands) {
    const a = cmd.args;
    if (cmd.command === 'moveTo') contours.push(cur = [[a[0], a[1]]]);
    else if (cmd.command === 'lineTo') cur.push([a[0], a[1]]);
    else if (cmd.command === 'quadraticCurveTo') {
      const [x0, y0] = cur[cur.length - 1];
      for (let i = 1; i <= 8; i++) {
        const t = i / 8, u = 1 - t;
        cur.push([u * u * x0 + 2 * u * t * a[0] + t * t * a[2], u * u * y0 + 2 * u * t * a[1] + t * t * a[3]]);
      }
    } else if (cmd.command === 'curveTo' || cmd.command === 'bezierCurveTo') cubic(cur[cur.length - 1], [a[0], a[1]], [a[2], a[3]], [a[4], a[5]]);
  }
  return { adv: run.positions[0].xAdvance, contours };
}

// 扫描线光栅化：非零环绕填充，返回覆盖率 0..1
function rasterize(contours) {
  let x0 = Infinity, y0 = -Infinity, x1 = -Infinity, y1 = Infinity;
  for (const c of contours) for (const [x, y] of c) { x0 = Math.min(x0, x); x1 = Math.max(x1, x); y0 = Math.max(y0, y); y1 = Math.min(y1, y); }
  if (!contours.length) return null;
  const left = Math.floor(x0 * scale), top = Math.floor(-y0 * scale);
  const w = Math.ceil(x1 * scale) - left + 1, h = Math.ceil(-y1 * scale) - top + 1;
  const alpha = new Float32Array(w * h);
  for (const c of contours) for (let i = 0; i < c.length; i++) { const p = c[i]; c[i] = [p[0] * scale, -p[1] * scale]; } // 转成像素坐标（y 向下）
  for (let py = 0; py < h; py++) for (let s = 0; s < SS; s++) {
    const y = top + py + (s + .5) / SS; // 与字形同一坐标系：位图第 0 行对应字形的最高像素
    const xs = [];
    for (const c of contours) for (let i = 0; i < c.length; i++) {
      const [ax, ay] = c[i], [bx, by] = c[(i + 1) % c.length];
      if ((ay <= y) === (by <= y)) continue;
      xs.push([ax + (y - ay) * (bx - ax) / (by - ay), by > ay ? 1 : -1]);
    }
    // 非零环绕规则：TrueType 的笔画轮廓会互相重叠，奇偶规则会把重叠处挖空
    xs.sort((p, q) => p[0] - q[0]);
    let winding = 0;
    for (let k = 0; k + 1 < xs.length; k++) {
      winding += xs[k][1];
      if (winding === 0) continue;
      // 轮廓是整字的绝对像素位置，写进位图前要减去字形最左列（left）。
      // 不减的话，左承不为 0 的字形（数字、字母、部分标点）会整体右移，右缘超出位图宽度的部分被丢掉：
      // 楷体的「1」左承 5、宽 10，只剩左上的起笔；「2」「9」右缘被切平。
      for (let px = Math.floor(xs[k][0]); px <= Math.floor(xs[k + 1][0]); px++) {
        const cover = Math.min(xs[k + 1][0], px + 1) - Math.max(xs[k][0], px);
        const col = px - left;
        if (cover > 0 && col >= 0 && col < w) alpha[py * w + col] += cover / SS;
      }
    }
  }
  return { left, top, w, h, alpha };
}

const glyphs = [];
for (const ch of chars) {
  const { adv, contours } = outline(ch);
  const r = rasterize(contours);
  if (!r) throw new Error(`${outName} 字形缺少轮廓：${ch}`);
  glyphs.push({ ch, cp: ch.codePointAt(0), adv: adv * scale, left: r.left, top: -r.top, w: r.w, h: r.h, alpha: r.alpha });
}
// 调试：设置环境变量 INK_ATLAS_DEBUG 为一个字符时，用字符画打印它的覆盖率
if (process.env.INK_ATLAS_DEBUG) {
  const g = glyphs.find((x) => x.ch === process.env.INK_ATLAS_DEBUG);
  if (g && g.alpha) for (let py = 0; py < g.h; py++) {
    let line = '';
    for (let px = 0; px < g.w; px++) line += ' .:-=+*#%@'[Math.min(9, Math.floor(g.alpha[py * g.w + px] * 9.99))];
    console.log(line);
  }
  else console.log('没有这个字形');
}

// 货架式排布进 2 的幂次宽度的图集
glyphs.sort((p, q) => q.h - p.h); // 高的排在一起，货架的行高更贴近字形本身，图集更省
const area = glyphs.reduce((n, g) => n + (g.w + PAD) * (g.h + PAD), 0);
const pow2 = (v) => { let p = 32; while (p < v) p *= 2; return p; };
const width = Math.max(256, pow2(Math.sqrt(area)));
let cx = PAD, cy = PAD, rowH = 0;
for (const g of glyphs) {
  if (cx + g.w + PAD > width) { cx = PAD; cy += rowH + PAD; rowH = 0; }
  rowH = Math.max(rowH, g.h);
  g.x = cx; g.y = cy;
  cx += g.w + PAD;
}
const height = cy + rowH + PAD;
const rgba = Buffer.alloc(width * height * 4, 255);
for (let i = 3; i < rgba.length; i += 4) rgba[i] = 0;
for (const g of glyphs) {
  for (let py = 0; py < g.h; py++) for (let px = 0; px < g.w; px++) {
    const a = Math.max(0, Math.min(1, g.alpha[py * g.w + px]));
    if (a > 0) rgba[((g.y + py) * width + g.x + px) * 4 + 3] = Math.round(a * 255);
  }
}

// PNG 编码（8 位 RGBA，每行滤字为 0）
function crc32(buf) {
  let c, crc = 0xffffffff;
  for (let n = 0; n < buf.length; n++) {
    c = (crc ^ buf[n]) & 0xff;
    for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
    crc = (crc >>> 8) ^ c;
  }
  return (crc ^ 0xffffffff) >>> 0;
}
function chunk(type, data) {
  const len = Buffer.alloc(4); len.writeUInt32BE(data.length);
  const body = Buffer.concat([Buffer.from(type), data]);
  const crc = Buffer.alloc(4); crc.writeUInt32BE(crc32(body));
  return Buffer.concat([len, body, crc]);
}
const ihdr = Buffer.alloc(13);
ihdr.writeUInt32BE(width, 0); ihdr.writeUInt32BE(height, 4); ihdr[8] = 8; ihdr[9] = 6;
const raw = Buffer.alloc((width * 4 + 1) * height);
for (let y = 0; y < height; y++) rgba.copy(raw, y * (width * 4 + 1) + 1, y * width * 4, (y + 1) * width * 4);
const png = Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', ihdr), chunk('IDAT', zlib.deflateSync(raw, { level: 9 })), chunk('IEND', Buffer.alloc(0))]);

// 度量文件：魔数 + 烘焙字号 + 字形数 + 每字（码点、图集位置、前进宽度、左承、基线到顶）
const bin = Buffer.alloc(11 + glyphs.length * 24);
bin.write('INKF1', 0, 'ascii'); bin.writeFloatLE(bakePx, 5); bin.writeUInt16LE(glyphs.length, 9);
glyphs.forEach((g, i) => {
  const o = 11 + i * 24;
  bin.writeUInt32LE(g.cp, o); bin.writeUInt16LE(g.x, o + 4); bin.writeUInt16LE(g.y, o + 6);
  bin.writeUInt16LE(g.w, o + 8); bin.writeUInt16LE(g.h, o + 10);
  bin.writeFloatLE(g.adv, o + 12); bin.writeFloatLE(g.left, o + 16); bin.writeFloatLE(g.top, o + 20);
});

const outDir = path.join(__dirname, '..', 'ZenithReborn', 'Assets', 'UI', 'Ink');
fs.mkdirSync(outDir, { recursive: true });
fs.writeFileSync(path.join(outDir, outName + '.png'), png);
fs.writeFileSync(path.join(outDir, outName + '.bin'), bin);
console.log(`${outName}: ${glyphs.length} 个字形，图集 ${width}x${height}，png ${png.length} 字节，bin ${bin.length} 字节，字形文件 ${path.basename(fontPath)}`);
