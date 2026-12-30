import { defineEngine } from "@orchestraion/engines";

const local = defineEngine({
  name: "local",
  prepare: (call) => call,
});

export default { engines: [local] };
