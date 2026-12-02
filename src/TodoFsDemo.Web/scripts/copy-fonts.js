// Copies the Fontsource font stylesheet and the woff2 files it references into
// wwwroot/fonts so they are served as static files.
//
// Why not bundle it? `bun build` inlines every font as a base64 data URI, which
// puts all subsets (thai, latin, latin-ext) into one render-blocking CSS file
// and defeats the browser's per-subset (unicode-range) loading. The stylesheet
// references its fonts as ./files/<name>.woff2, so they must stay in files/.
//
// To use another Fontsource font, change `pkg` (and --font-sans in app.css).
import { cpSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";

const pkg = "node_modules/@fontsource-variable/noto-sans-thai";
const to = "wwwroot/fonts";

const css = readFileSync(`${pkg}/wght.css`, "utf8");
mkdirSync(`${to}/files`, { recursive: true });

const files = [...css.matchAll(/url\(\.\/files\/([^)]+\.woff2)\)/g)].map((m) => m[1]);
if (files.length === 0) throw new Error(`No woff2 files found in ${pkg}/wght.css`);

for (const file of files) cpSync(`${pkg}/files/${file}`, `${to}/files/${file}`);
writeFileSync(`${to}/fonts.css`, css);

console.log(`Copied fonts.css and ${files.length} font files to ${to}`);
