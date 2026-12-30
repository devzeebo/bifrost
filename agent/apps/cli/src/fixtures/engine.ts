import { defineEngine } from "@orchestraion/engines";

const affinity = defineEngine({
  name: "affinity",
  prepare: (call) => call,
});

export default affinity;
