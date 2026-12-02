// Copies the Remix Icon stylesheet and web fonts into wwwroot so they can be
// served as static files. The CSS references its fonts by relative path, so
// they must stay next to remixicon.css.
import { cpSync, mkdirSync } from "node:fs";

const from = "node_modules/remixicon/fonts";
const to = "wwwroot/vendor/remixicon";

mkdirSync(to, { recursive: true });
for (const file of ["remixicon.css", "remixicon.woff2", "remixicon.woff"]) {
  cpSync(`${from}/${file}`, `${to}/${file}`);
}
console.log(`Copied Remix Icon assets to ${to}`);
