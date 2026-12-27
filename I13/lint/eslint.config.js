import tseslint from "typescript-eslint";

export default tseslint.config(tseslint.configs.recommendedTypeChecked, {
  files: ["src/**/*.ts"],
  languageOptions: {
    parserOptions: {
      projectService: { EXPERIMENTAL_backend: "tsgo" },
      tsconfigRootDir: import.meta.dirname,
    },
  },
});
