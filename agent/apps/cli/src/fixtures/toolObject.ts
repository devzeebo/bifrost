import { defineTool } from "@bifrost-ai/tools";

const ping = defineTool({
  name: "ping",
  description: "Replies with pong",
  parameters: "{}",
  execute: () => "pong",
});

export default { tools: [ping] };
