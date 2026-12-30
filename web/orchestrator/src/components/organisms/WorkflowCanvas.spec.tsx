import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, vi } from "vitest";
import test, { withAspect } from "vitest-gwt";
import { emptyDrawing, moveNode } from "../../workflows/drawing";
import type { WorkflowDrawing } from "../../workflows/types";
import {
  WorkflowCanvas,
  type WorkflowCanvasNodeFace,
} from "./WorkflowCanvas";

describe("WorkflowCanvas view mode", () => {
  withAspect(reset, reset);

  test("allows selection without moving nodes", {
    given: {
      a_drawing_with_a_movable_node,
    },
    when: {
      the_canvas_renders_in_view_mode,
      the_node_is_pointer_dragged,
    },
    then: {
      the_node_was_selected,
      move_was_not_called,
    },
  });

  test("applies execution face chrome on nodes", {
    given: {
      a_drawing_with_a_movable_node,
      a_running_face_for_the_node,
    },
    when: {
      the_canvas_renders_in_view_mode_with_faces,
    },
    then: {
      the_node_exposes_the_running_face,
    },
  });
});

describe("WorkflowCanvas pan and zoom", () => {
  withAspect(reset, reset);

  test("zooms with the mouse wheel", {
    given: {
      a_drawing_with_a_movable_node,
    },
    when: {
      the_canvas_renders_in_edit_mode,
      the_wheel_scrolls_up,
    },
    then: {
      the_world_is_zoomed_in,
    },
  });

  test("clamps zoom to the maximum", {
    given: {
      a_drawing_with_a_movable_node,
    },
    when: {
      the_canvas_renders_in_edit_mode,
      the_wheel_scrolls_up_repeatedly,
    },
    then: {
      the_world_scale_is_at_most_the_maximum,
    },
  });

  test("pans when the background is dragged", {
    given: {
      a_drawing_with_a_movable_node,
    },
    when: {
      the_canvas_renders_in_view_mode,
      the_background_is_pointer_dragged,
    },
    then: {
      the_world_is_translated,
      the_selection_was_cleared,
    },
  });

  test("moves nodes by the zoom-adjusted drag distance", {
    given: {
      a_drawing_with_a_movable_node,
    },
    when: {
      the_canvas_renders_in_edit_mode,
      the_wheel_scrolls_up,
      the_node_is_pointer_dragged,
    },
    then: {
      the_node_moved_by_the_scaled_distance,
    },
  });
});

type Context = {
  drawing: WorkflowDrawing;
  selectedNodeId: string | null;
  onSelectNode: (nodeId: string | null) => void;
  onMoveNode: (nodeId: string, x: number, y: number) => void;
  selectCalls: string[];
  moveCalls: number;
  lastMove: { x: number; y: number } | null;
  nodeFaces: Map<string, WorkflowCanvasNodeFace> | undefined;
};

function reset(this: Context) {
  cleanup();
  vi.restoreAllMocks();
  this.drawing = emptyDrawing("wf");
  this.selectedNodeId = null;
  this.selectCalls = [];
  this.moveCalls = 0;
  this.nodeFaces = undefined;
  this.onSelectNode = (nodeId: string | null) => {
    this.selectCalls.push(nodeId ?? "null");
    this.selectedNodeId = nodeId;
  };
  this.lastMove = null;
  this.onMoveNode = (_nodeId: string, x: number, y: number) => {
    this.moveCalls += 1;
    this.lastMove = { x, y };
  };
  Element.prototype.setPointerCapture = () => {};
  Element.prototype.releasePointerCapture = () => {};
}

function a_drawing_with_a_movable_node(this: Context) {
  const inputId = this.drawing.nodes[0]!.id;
  this.drawing = moveNode(this.drawing, inputId, 80, 60);
}

function a_running_face_for_the_node(this: Context) {
  const nodeId = this.drawing.nodes[0]!.id;
  this.nodeFaces = new Map([[nodeId, "running"]]);
}

function the_canvas_renders_in_view_mode(this: Context) {
  render(
    <div style={{ width: 800, height: 600 }}>
      <WorkflowCanvas
        drawing={this.drawing}
        selectedNodeId={this.selectedNodeId}
        highlight={null}
        interactionMode="view"
        {...(this.nodeFaces ? { nodeFaces: this.nodeFaces } : {})}
        onSelectNode={this.onSelectNode}
        onMoveNode={this.onMoveNode}
        onConnect={() => {}}
        onRemoveConnection={() => {}}
      />
    </div>,
  );
}

function the_canvas_renders_in_view_mode_with_faces(this: Context) {
  the_canvas_renders_in_view_mode.call(this);
}

function the_node_exposes_the_running_face(this: Context) {
  const nodeId = this.drawing.nodes[0]!.id;
  const node = document.querySelector(`[data-workflow-node="${nodeId}"]`);
  expect(node).not.toBeNull();
  expect(node!.getAttribute("data-execution-face")).toBe("running");
  expect(node!.className).toContain("animate-orchestraion-pulse");
}

function the_canvas_renders_in_edit_mode(this: Context) {
  render(
    <div style={{ width: 800, height: 600 }}>
      <WorkflowCanvas
        drawing={this.drawing}
        selectedNodeId={this.selectedNodeId}
        highlight={null}
        onSelectNode={this.onSelectNode}
        onMoveNode={this.onMoveNode}
        onConnect={() => {}}
        onRemoveConnection={() => {}}
      />
    </div>,
  );
}

const world = () => {
  const element = document.querySelector("[data-workflow-world]");
  expect(element).not.toBeNull();
  return element as HTMLElement;
};

const worldScale = (): number => {
  const match = /scale\(([^)]+)\)/.exec(world().style.transform);
  expect(match).not.toBeNull();
  return Number(match![1]);
};

function the_wheel_scrolls_up(this: Context) {
  fireEvent.wheel(world().parentElement!, {
    deltaY: -200,
    clientX: 0,
    clientY: 0,
  });
}

function the_wheel_scrolls_up_repeatedly(this: Context) {
  for (let i = 0; i < 50; i += 1) {
    fireEvent.wheel(world().parentElement!, {
      deltaY: -500,
      clientX: 0,
      clientY: 0,
    });
  }
}

function the_world_is_zoomed_in(this: Context) {
  expect(worldScale()).toBeGreaterThan(1);
}

function the_world_scale_is_at_most_the_maximum(this: Context) {
  expect(worldScale()).toBe(2);
}

function the_background_is_pointer_dragged(this: Context) {
  const surface = world().parentElement!;
  fireEvent.pointerDown(surface, { clientX: 300, clientY: 300, pointerId: 1 });
  fireEvent.pointerMove(surface, { clientX: 350, clientY: 320, pointerId: 1 });
  fireEvent.pointerUp(surface, { clientX: 350, clientY: 320, pointerId: 1 });
}

function the_world_is_translated(this: Context) {
  expect(world().style.transform).toContain("translate(50px, 20px)");
}

function the_selection_was_cleared(this: Context) {
  expect(this.selectCalls).toEqual(["null"]);
}

function the_node_moved_by_the_scaled_distance(this: Context) {
  const scale = worldScale();
  expect(this.lastMove).not.toBeNull();
  expect(this.lastMove!.x).toBeCloseTo(80 + 40 / scale);
  expect(this.lastMove!.y).toBeCloseTo(60 + 30 / scale);
}

function the_node_is_pointer_dragged(this: Context) {
  const nodeId = this.drawing.nodes[0]!.id;
  const node = document.querySelector(`[data-workflow-node="${nodeId}"]`);
  expect(node).not.toBeNull();
  fireEvent.pointerDown(node!, { clientX: 100, clientY: 100, pointerId: 1 });
  const surface = world().parentElement;
  expect(surface).not.toBeNull();
  fireEvent.pointerMove(surface!, { clientX: 140, clientY: 130, pointerId: 1 });
  fireEvent.pointerUp(surface!, { clientX: 140, clientY: 130, pointerId: 1 });
}

function the_node_was_selected(this: Context) {
  expect(this.selectCalls).toContain(this.drawing.nodes[0]!.id);
  expect(screen.getByText("Work item")).toBeTruthy();
}

function move_was_not_called(this: Context) {
  expect(this.moveCalls).toBe(0);
}
