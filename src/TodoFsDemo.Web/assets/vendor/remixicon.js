// Tailwind plugin that turns Remix Icon SVGs into CSS-mask classes, the same
// idea as Phoenix's `assets/vendor/heroicons.js`.
//
//   <span class="ri-sun-line size-4"></span>
//
// Icons are read from node_modules/remixicon/icons and only the ones used in
// your source files end up in the compiled app.css.
import plugin from "tailwindcss/plugin";
import { readdirSync, readFileSync } from "node:fs";
import { basename, join } from "node:path";
import { fileURLToPath } from "node:url";

const iconsDir = fileURLToPath(
  new URL("../../node_modules/remixicon/icons", import.meta.url),
);

const values = {};
for (const category of readdirSync(iconsDir, { withFileTypes: true })) {
  if (!category.isDirectory()) continue;
  const dir = join(iconsDir, category.name);
  for (const file of readdirSync(dir)) {
    if (!file.endsWith(".svg")) continue;
    const name = basename(file, ".svg");
    values[name] = { name, fullPath: join(dir, file) };
  }
}

export default plugin(function ({ matchComponents }) {
  matchComponents(
    {
      ri: ({ name, fullPath }) => {
        const content = encodeURIComponent(
          readFileSync(fullPath, "utf8").replace(/\r?\n|\r/g, ""),
        );
        return {
          [`--ri-${name}`]: `url('data:image/svg+xml;utf8,${content}')`,
          "-webkit-mask": `var(--ri-${name})`,
          mask: `var(--ri-${name})`,
          "mask-repeat": "no-repeat",
          "mask-size": "100% 100%",
          "background-color": "currentColor",
          "vertical-align": "middle",
          display: "inline-block",
          width: "1.5rem",
          height: "1.5rem",
        };
      },
    },
    { values },
  );
});
