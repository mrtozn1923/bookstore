// Compiles every non-partial .scss file twice: with the last 1.x Sass, where every
// deprecation removed in Dart Sass 2 is fatal, and with Dart Sass 2 itself.
// Reports errors from either compiler and any difference between the two outputs.
import { readdirSync } from "node:fs";
import { join } from "node:path";
import * as sass1 from "sass";
import * as sass2 from "sass2";

const files = readdirSync("src", { recursive: true })
    .filter((f) => f.endsWith(".scss") && !f.split(/[\\/]/).pop().startsWith("_"))
    .map((f) => join("src", f));

const options = {
    loadPaths: ["src/styles", "node_modules"],
    style: "compressed",
    logger: sass1.Logger.silent,
};

let failed = 0;
for (const file of files) {
    try {
        const before = sass1.compile(file, { ...options, fatalDeprecations: [sass1.deprecations.dartSass2] }).css;
        const after = sass2.compile(file, options).css;
        if (before !== after) {
            throw new Error("Dart Sass 2 output differs from 1.x");
        }
    } catch (error) {
        failed++;
        const where = error.span ? `${error.span.url?.pathname.split("/src/").pop()}:${error.span.start.line + 1}` : "";
        console.log(`FAIL ${file}\n${(error.sassMessage ?? error.message).split("\n")[0]}\n  ${where}`);
    }
}
console.log(`${files.length} files, ${failed} failed (Sass ${sass1.info.split(/\s/)[1]} -> ${sass2.info.split(/\s/)[1]})`);
process.exitCode = failed ? 1 : 0;
