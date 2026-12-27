import { resolve } from "node:path";
import { SyntaxKind } from "typescript/ast";
import { isFunctionDeclaration } from "typescript/ast/is";
import { API, SignatureKind } from "typescript/sync";

const configFile = resolve("tsconfig.json");

using api = new API();
using snapshot = api.createSnapshot({ openProjects: [configFile] });

const project = snapshot.getConfiguredProject(configFile);
if (!project) {
  throw new Error(`Project not found: ${configFile}`);
}
const { program, checker } = project;

for (const fileName of program.getSourceFileNames()) {
  if (!fileName.includes("/src/")) continue;
  const sourceFile = program.getSourceFile(fileName);

  for (const statement of sourceFile?.statements ?? []) {
    if (!isFunctionDeclaration(statement) || !statement.name || statement.type) continue;
    if (!statement.modifiers?.some((m) => m.kind === SyntaxKind.ExportKeyword)) continue;

    const type = checker.getTypeAtLocation(statement.name);
    const [signature] = checker.getSignaturesOfType(type, SignatureKind.Call);
    const returnType = checker.typeToString(checker.getReturnTypeOfSignature(signature));
    console.log(`${fileName.split("/").at(-1)}: ${statement.name.text}(): ${returnType}`);
  }
}
