import { defineTool } from "@orchestraion/tools";

const echo = defineTool({
  name: "echo",
  description: "Echoes text",
  parameters: "{}",
  execute: () => "ok",
});

export default [echo];
