import { defineConfig } from "vite-plus";

export default defineConfig({
  pack: {
    // The package is consumed from source (`exports` -> ./src/index.ts) and imports the shared
    // lib/type-schema outside this project, which tsgo cannot emit declarations for.
    dts: false,
  },
  lint: {
    options: {
      typeAware: true,
      typeCheck: true,
    },
  },
  fmt: {},
  test: {
    include: ["src/**/*.spec.ts"],
  },
});
