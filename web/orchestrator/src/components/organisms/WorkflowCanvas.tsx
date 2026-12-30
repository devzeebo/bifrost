import {
  useEffect,
  useMemo,
  useRef,
  useState,
  type KeyboardEvent as ReactKeyboardEvent,
  type PointerEvent as ReactPointerEvent,
} from "react";
import {
  isExecuteWorkflowNode,
  isGateNode,
  isRetryNode,
  isWorkflowOutputNode,
  isWorkItemInputNode,
  RETRY_RETRY_PORT,
} from "../../workflows/drawing";
import type {
  SaveRefusalHighlight,
  WorkflowDrawing,
  WorkflowNode,
} from "../../workflows/types";

const NODE_WIDTH = 200;
const PORT_SIZE = 12;
const HEADER_HEIGHT = 36;
const PORT_ROW = 28;
const KEYBOARD_NUDGE = 8;
const MIN_SCALE = 0.25;
const MAX_SCALE = 2;
const ZOOM_SENSITIVITY = 0.0015;

type Viewport = {
  readonly x: number;
  readonly y: number;
  readonly scale: number;
};

type PanState = {
  readonly pointerStartX: number;
  readonly pointerStartY: number;
  readonly originX: number;
  readonly originY: number;
};

const INITIAL_VIEWPORT: Viewport = { x: 0, y: 0, scale: 1 };

export type WorkflowCanvasInteractionMode = "edit" | "view";

export type WorkflowCanvasNodeFace =
  | "running"
  | "succeeded"
  | "failed"
  | "waiting"
  | "idle";

type WorkflowCanvasProps = {
  readonly drawing: WorkflowDrawing;
  readonly selectedNodeId: string | null;
  readonly highlight: SaveRefusalHighlight | null;
  readonly disabled?: boolean;
  /** `view` allows selection but blocks drag, connect, and delete. */
  readonly interactionMode?: WorkflowCanvasInteractionMode;
  /** Optional execution faces keyed by workflow node id (view mode). */
  readonly nodeFaces?: ReadonlyMap<string, WorkflowCanvasNodeFace>;
  readonly onSelectNode: (nodeId: string | null) => void;
  readonly onMoveNode: (nodeId: string, x: number, y: number) => void;
  readonly onConnect: (outputPortId: string, inputPortId: string) => void;
  readonly onRemoveConnection: (connectionId: string) => void;
};

type DragNode = {
  readonly nodeId: string;
  readonly originX: number;
  readonly originY: number;
  readonly pointerStartX: number;
  readonly pointerStartY: number;
};

type LinkDraft = {
  readonly fromPortId: string;
  readonly fromKind: "input" | "output";
  readonly x: number;
  readonly y: number;
};

export const WorkflowCanvas = ({
  drawing,
  selectedNodeId,
  highlight,
  disabled = false,
  interactionMode = "edit",
  nodeFaces,
  onSelectNode,
  onMoveNode,
  onConnect,
  onRemoveConnection,
}: WorkflowCanvasProps) => {
  const surfaceRef = useRef<HTMLDivElement>(null);
  const linkDraftRef = useRef<LinkDraft | null>(null);
  const viewportRef = useRef<Viewport>(INITIAL_VIEWPORT);
  const panRef = useRef<PanState | null>(null);
  const [drag, setDrag] = useState<DragNode | null>(null);
  const [linkDraft, setLinkDraft] = useState<LinkDraft | null>(null);
  const [viewport, setViewportState] = useState<Viewport>(INITIAL_VIEWPORT);
  const [panning, setPanning] = useState(false);
  const editable = !disabled && interactionMode === "edit";
  const selectable = !disabled;

  const setViewport = (next: Viewport) => {
    viewportRef.current = next;
    setViewportState(next);
  };

  useEffect(() => {
    linkDraftRef.current = linkDraft;
  }, [linkDraft]);

  useEffect(() => {
    const surface = surfaceRef.current;
    if (!surface) {
      return;
    }
    const onWheel = (event: WheelEvent) => {
      event.preventDefault();
      const current = viewportRef.current;
      const nextScale = Math.min(
        MAX_SCALE,
        Math.max(
          MIN_SCALE,
          current.scale * Math.exp(-event.deltaY * ZOOM_SENSITIVITY),
        ),
      );
      if (nextScale === current.scale) {
        return;
      }
      const rect = surface.getBoundingClientRect();
      const cx = event.clientX - rect.left;
      const cy = event.clientY - rect.top;
      const ratio = nextScale / current.scale;
      const next = {
        x: cx - (cx - current.x) * ratio,
        y: cy - (cy - current.y) * ratio,
        scale: nextScale,
      };
      viewportRef.current = next;
      setViewportState(next);
    };
    surface.addEventListener("wheel", onWheel, { passive: false });
    return () => {
      surface.removeEventListener("wheel", onWheel);
    };
  }, []);

  const portCenters = useMemo(
    () => buildPortCenters(drawing.nodes),
    [drawing.nodes],
  );

  const reworkInputPortIds = useMemo(() => {
    const ids = new Set<string>();
    for (const node of drawing.nodes) {
      if (!isRetryNode(node)) {
        continue;
      }
      const retryPort = node.inputs.find(
        (port) => port.name === RETRY_RETRY_PORT,
      );
      if (retryPort) {
        ids.add(retryPort.id);
      }
    }
    return ids;
  }, [drawing.nodes]);

  const highlightedConnections = new Set(highlight?.connectionIds ?? []);
  const highlightedNodes = new Set(highlight?.nodeIds ?? []);

  const toLocal = (clientX: number, clientY: number) => {
    const rect = surfaceRef.current?.getBoundingClientRect();
    if (!rect) {
      return { x: clientX, y: clientY };
    }
    const { x, y, scale } = viewportRef.current;
    return {
      x: (clientX - rect.left - x) / scale,
      y: (clientY - rect.top - y) / scale,
    };
  };

  const moveNodeTo = (nodeId: string, x: number, y: number) => {
    if (!drawing.nodes.some((candidate) => candidate.id === nodeId)) {
      return;
    }
    onMoveNode(nodeId, x, y);
  };

  const clearLinkDraft = () => {
    linkDraftRef.current = null;
    setLinkDraft(null);
  };

  const connectPorts = (
    fromPortId: string,
    fromKind: "input" | "output",
    targetPortId: string,
    targetKind: "input" | "output",
  ) => {
    if (fromPortId === targetPortId) {
      return;
    }
    if (fromKind === "output" && targetKind === "input") {
      onConnect(fromPortId, targetPortId);
      return;
    }
    if (fromKind === "input" && targetKind === "output") {
      onConnect(targetPortId, fromPortId);
    }
  };

  const finishLinkAt = (clientX: number, clientY: number) => {
    const draft = linkDraftRef.current;
    if (!draft) {
      return;
    }

    const target = portUnderPoint(clientX, clientY);
    clearLinkDraft();

    if (!target) {
      return;
    }

    connectPorts(draft.fromPortId, draft.fromKind, target.portId, target.kind);
  };

  const startLinkDraft = (portId: string, kind: "input" | "output") => {
    const center = portCenters.get(portId);
    const draft = {
      fromPortId: portId,
      fromKind: kind,
      x: center?.x ?? 0,
      y: center?.y ?? 0,
    };
    linkDraftRef.current = draft;
    setLinkDraft(draft);
  };

  const activatePort = (portId: string, kind: "input" | "output") => {
    const draft = linkDraftRef.current;
    if (!draft) {
      startLinkDraft(portId, kind);
      return;
    }
    if (draft.fromPortId === portId) {
      clearLinkDraft();
      return;
    }
    connectPorts(draft.fromPortId, draft.fromKind, portId, kind);
    clearLinkDraft();
  };

  const onNodePointerDown = (event: ReactPointerEvent, node: WorkflowNode) => {
    if (!selectable || isPortTarget(event.target)) {
      return;
    }
    event.preventDefault();
    onSelectNode(node.id);
    if (!editable) {
      return;
    }
    surfaceRef.current?.setPointerCapture(event.pointerId);
    setDrag({
      nodeId: node.id,
      originX: node.position.x,
      originY: node.position.y,
      pointerStartX: event.clientX,
      pointerStartY: event.clientY,
    });
  };

  const onNodeKeyDown = (event: ReactKeyboardEvent, node: WorkflowNode) => {
    if (!selectable) {
      return;
    }
    if (event.key === "Enter" || event.key === " ") {
      event.preventDefault();
      onSelectNode(node.id);
      return;
    }
    if (!editable) {
      return;
    }
    let dx = 0;
    let dy = 0;
    if (event.key === "ArrowLeft") {
      dx = -KEYBOARD_NUDGE;
    } else if (event.key === "ArrowRight") {
      dx = KEYBOARD_NUDGE;
    } else if (event.key === "ArrowUp") {
      dy = -KEYBOARD_NUDGE;
    } else if (event.key === "ArrowDown") {
      dy = KEYBOARD_NUDGE;
    } else {
      return;
    }
    event.preventDefault();
    onSelectNode(node.id);
    moveNodeTo(node.id, node.position.x + dx, node.position.y + dy);
  };

  const onSurfacePointerMove = (event: ReactPointerEvent) => {
    const pan = panRef.current;
    if (pan) {
      setViewport({
        ...viewportRef.current,
        x: pan.originX + (event.clientX - pan.pointerStartX),
        y: pan.originY + (event.clientY - pan.pointerStartY),
      });
      return;
    }
    if (!editable) {
      return;
    }
    if (drag) {
      const { scale } = viewportRef.current;
      const dx = (event.clientX - drag.pointerStartX) / scale;
      const dy = (event.clientY - drag.pointerStartY) / scale;
      moveNodeTo(drag.nodeId, drag.originX + dx, drag.originY + dy);
      return;
    }
    const draft = linkDraftRef.current;
    if (draft) {
      const point = toLocal(event.clientX, event.clientY);
      const next = { ...draft, x: point.x, y: point.y };
      linkDraftRef.current = next;
      setLinkDraft(next);
    }
  };

  const onSurfacePointerUp = (event: ReactPointerEvent) => {
    if (editable && linkDraftRef.current) {
      finishLinkAt(event.clientX, event.clientY);
    }
    panRef.current = null;
    setPanning(false);
    setDrag(null);
    const surface = surfaceRef.current;
    if (
      surface &&
      typeof surface.hasPointerCapture === "function" &&
      surface.hasPointerCapture(event.pointerId) &&
      typeof surface.releasePointerCapture === "function"
    ) {
      surface.releasePointerCapture(event.pointerId);
    }
  };

  const onPortPointerDown = (
    event: ReactPointerEvent,
    portId: string,
    kind: "input" | "output",
  ) => {
    if (!editable) {
      return;
    }
    event.preventDefault();
    event.stopPropagation();
    const point = toLocal(event.clientX, event.clientY);
    const draft = {
      fromPortId: portId,
      fromKind: kind,
      x: point.x,
      y: point.y,
    };
    linkDraftRef.current = draft;
    setLinkDraft(draft);
    surfaceRef.current?.setPointerCapture(event.pointerId);
  };

  const onSurfacePointerDown = (event: ReactPointerEvent) => {
    if (event.target !== surfaceRef.current) {
      return;
    }
    panRef.current = {
      pointerStartX: event.clientX,
      pointerStartY: event.clientY,
      originX: viewportRef.current.x,
      originY: viewportRef.current.y,
    };
    setPanning(true);
    surfaceRef.current?.setPointerCapture?.(event.pointerId);
    if (!selectable) {
      return;
    }
    clearLinkDraft();
    onSelectNode(null);
  };

  return (
    <div
      ref={surfaceRef}
      className={`relative h-full min-h-0 overflow-hidden border border-line bg-ink ${
        panning ? "cursor-grabbing" : "cursor-grab"
      }`}
      onPointerDown={onSurfacePointerDown}
      onPointerMove={onSurfacePointerMove}
      onPointerUp={onSurfacePointerUp}
      onPointerCancel={onSurfacePointerUp}
    >
      <div
        data-workflow-world
        className="pointer-events-none absolute top-0 left-0 h-0 w-0"
        style={{
          transform: `translate(${viewport.x}px, ${viewport.y}px) scale(${viewport.scale})`,
          transformOrigin: "0 0",
        }}
      >
        <svg className="pointer-events-none absolute top-0 left-0 h-px w-px overflow-visible">
          {drawing.connections.map((connection) => {
            const from = portCenters.get(connection.outputPortId);
            const to = portCenters.get(connection.inputPortId);
            if (!from || !to) {
              return null;
            }
            const hot = highlightedConnections.has(connection.id);
            const rework = reworkInputPortIds.has(connection.inputPortId);
            const stroke = hot
              ? rework
                ? "var(--color-rework)"
                : "var(--color-signal)"
              : rework
                ? "var(--color-rework-dim)"
                : "var(--color-signal-dim)";
            return (
              <g key={connection.id} className="pointer-events-auto">
                <path
                  d={bezier(from.x, from.y, to.x, to.y)}
                  fill="none"
                  stroke={stroke}
                  strokeWidth={hot ? 3 : 2}
                />
                <path
                  d={bezier(from.x, from.y, to.x, to.y)}
                  fill="none"
                  stroke="transparent"
                  strokeWidth={12}
                  role="button"
                  tabIndex={editable ? 0 : -1}
                  aria-label="Remove connection"
                  className={`outline-none focus:stroke-signal ${editable ? "cursor-pointer" : ""}`}
                  onClick={(event) => {
                    event.stopPropagation();
                    if (editable) {
                      onRemoveConnection(connection.id);
                    }
                  }}
                  onKeyDown={(event) => {
                    if (!editable) {
                      return;
                    }
                    if (
                      event.key === "Enter" ||
                      event.key === " " ||
                      event.key === "Delete"
                    ) {
                      event.preventDefault();
                      event.stopPropagation();
                      onRemoveConnection(connection.id);
                    }
                  }}
                />
              </g>
            );
          })}
          {editable && linkDraft
            ? (() => {
                const from = portCenters.get(linkDraft.fromPortId);
                if (!from) {
                  return null;
                }
                const start =
                  linkDraft.fromKind === "output"
                    ? from
                    : { x: linkDraft.x, y: linkDraft.y };
                const end =
                  linkDraft.fromKind === "output"
                    ? { x: linkDraft.x, y: linkDraft.y }
                    : from;
                return (
                  <path
                    d={bezier(start.x, start.y, end.x, end.y)}
                    fill="none"
                    stroke="var(--color-signal)"
                    strokeWidth={2}
                    strokeDasharray="6 4"
                  />
                );
              })()
            : null}
        </svg>

        {drawing.nodes.map((node) => {
          const selected = selectedNodeId === node.id;
          const hot = highlightedNodes.has(node.id);
          const height = nodeHeight(node);
          const entry = isWorkItemInputNode(node);
          const gate = isGateNode(node);
          const retry = isRetryNode(node);
          const exit = isWorkflowOutputNode(node);
          const execute = isExecuteWorkflowNode(node);
          const face = nodeFaces?.get(node.id) ?? "idle";
          const chrome = nodeChrome({ entry, exit, execute, gate, retry, hot, selected, face });
          return (
            <div
              key={node.id}
              role="button"
              tabIndex={selectable ? 0 : -1}
              data-workflow-node={node.id}
              data-work-item-input={entry ? "true" : undefined}
              data-workflow-gate={gate ? "true" : undefined}
              data-workflow-retry={retry ? "true" : undefined}
              data-workflow-output={exit ? "true" : undefined}
              data-execute-workflow={execute ? "true" : undefined}
              data-execution-face={face !== "idle" ? face : undefined}
              onPointerDown={(event) => onNodePointerDown(event, node)}
              onKeyDown={(event) => onNodeKeyDown(event, node)}
              className={`pointer-events-auto absolute flex flex-col border select-none ${
                editable ? "cursor-grab" : "cursor-pointer"
              } ${chrome.shell} ${disabled ? "opacity-60" : ""} ${
                face === "running" ? "animate-orchestraion-pulse" : ""
              }`}
              style={{
                left: node.position.x,
                top: node.position.y,
                width: NODE_WIDTH,
                minHeight: height,
              }}
            >
              <div
                className={`border-b px-3 py-2 text-sm text-fg ${chrome.header}`}
              >
                <span className="flex items-center gap-2">
                  {gate ? <GateMark /> : null}
                  {retry ? <RetryMark /> : null}
                  {execute ? <ExecuteMark /> : null}
                  {face === "running" ? <RunningMark /> : null}
                  {face === "succeeded" ? <SucceededMark /> : null}
                  <span className={gate || retry ? "tracking-[0.06em] uppercase" : ""}>
                    {node.name}
                  </span>
                </span>
              </div>
              <div className="flex justify-between gap-2 px-2 py-2">
                <div className="flex flex-col gap-2">
                  {node.inputs.map((port) => (
                    <PortHandle
                      key={port.id}
                      portId={port.id}
                      kind="input"
                      label={port.name}
                      side="left"
                      disabled={!editable}
                      onPointerDown={(event) =>
                        onPortPointerDown(event, port.id, "input")
                      }
                      onActivate={() => {
                        if (editable) {
                          activatePort(port.id, "input");
                        }
                      }}
                    />
                  ))}
                </div>
                <div className="flex flex-col gap-2">
                  {node.outputs.map((port) => (
                    <PortHandle
                      key={port.id}
                      portId={port.id}
                      kind="output"
                      label={port.name}
                      side="right"
                      disabled={!editable}
                      onPointerDown={(event) =>
                        onPortPointerDown(event, port.id, "output")
                      }
                      onActivate={() => {
                        if (editable) {
                          activatePort(port.id, "output");
                        }
                      }}
                    />
                  ))}
                </div>
              </div>
              <p
                className={`px-3 pb-2 text-[10px] tracking-[0.16em] uppercase ${chrome.footer}`}
              >
                {entry
                  ? "work item input"
                  : exit
                    ? "workflow output"
                  : execute
                    ? "execute workflow"
                  : gate
                    ? "waits · then branches"
                    : retry
                      ? "coalesce · rework loop"
                      : (node.definition?.style ?? "undefined")}
              </p>
            </div>
          );
        })}
      </div>

      {highlight ? (
        <div className="pointer-events-none absolute right-3 bottom-3 left-3 border border-signal bg-surface/95 px-3 py-2 text-sm text-signal">
          {highlight.message}
        </div>
      ) : null}
    </div>
  );
};

type PortHandleProps = {
  readonly portId: string;
  readonly kind: "input" | "output";
  readonly label: string;
  readonly side: "left" | "right";
  readonly disabled: boolean;
  readonly onPointerDown: (event: ReactPointerEvent) => void;
  readonly onActivate: () => void;
};

const PortHandle = ({
  portId,
  kind,
  label,
  side,
  disabled,
  onPointerDown,
  onActivate,
}: PortHandleProps) => (
  <div
    className={`flex items-center gap-2 ${side === "right" ? "flex-row-reverse" : "flex-row"}`}
  >
    <button
      type="button"
      data-workflow-port={portId}
      data-workflow-port-kind={kind}
      aria-label={label}
      disabled={disabled}
      onPointerDown={onPointerDown}
      onKeyDown={(event) => {
        if (event.key === "Enter" || event.key === " ") {
          event.preventDefault();
          event.stopPropagation();
          onActivate();
        }
      }}
      className="-m-2 flex items-center justify-center rounded-full p-2 disabled:opacity-50"
    >
      <span
        className="block rounded-full border border-signal-dim bg-ink"
        style={{ width: PORT_SIZE, height: PORT_SIZE }}
      />
    </button>
    <span className="max-w-[4.5rem] truncate text-[11px] text-muted">
      {label}
    </span>
  </div>
);

const isPortTarget = (target: EventTarget | null): boolean => {
  if (!(target instanceof Element)) {
    return false;
  }
  return target.closest("[data-workflow-port]") !== null;
};

const portUnderPoint = (
  clientX: number,
  clientY: number,
): { readonly portId: string; readonly kind: "input" | "output" } | null => {
  const element = document.elementFromPoint(clientX, clientY);
  if (!(element instanceof Element)) {
    return null;
  }
  const port = element.closest("[data-workflow-port]");
  if (!(port instanceof HTMLElement)) {
    return null;
  }
  const portId = port.dataset.workflowPort;
  const kind = port.dataset.workflowPortKind;
  if (!portId || (kind !== "input" && kind !== "output")) {
    return null;
  }
  return { portId, kind };
};

const nodeHeight = (node: WorkflowNode): number => {
  const rows = Math.max(node.inputs.length, node.outputs.length, 1);
  return HEADER_HEIGHT + rows * PORT_ROW + 28;
};

const buildPortCenters = (nodes: readonly WorkflowNode[]) => {
  const centers = new Map<string, { x: number; y: number }>();
  for (const node of nodes) {
    node.inputs.forEach((port, index) => {
      centers.set(port.id, {
        x: node.position.x,
        y: node.position.y + HEADER_HEIGHT + index * PORT_ROW + PORT_ROW / 2,
      });
    });
    node.outputs.forEach((port, index) => {
      centers.set(port.id, {
        x: node.position.x + NODE_WIDTH,
        y: node.position.y + HEADER_HEIGHT + index * PORT_ROW + PORT_ROW / 2,
      });
    });
  }
  return centers;
};

const nodeChrome = ({
  entry,
  exit,
  execute,
  gate,
  retry,
  hot,
  selected,
  face,
}: {
  readonly entry: boolean;
  readonly exit: boolean;
  readonly execute: boolean;
  readonly gate: boolean;
  readonly retry: boolean;
  readonly hot: boolean;
  readonly selected: boolean;
  readonly face: WorkflowCanvasNodeFace;
}): { readonly shell: string; readonly header: string; readonly footer: string } => {
  const faceBorder =
    face === "running"
      ? "border-signal"
      : face === "failed"
        ? "border-signal"
        : face === "succeeded"
          ? "border-signal-dim"
          : face === "waiting"
            ? "border-line"
            : null;
  const focusBorder = hot
    ? "border-signal"
    : faceBorder !== null
      ? faceBorder
      : selected
        ? "border-signal-dim"
        : null;

  if (gate) {
    return {
      // Square barrier card — silhouette + small header mark only.
      shell: `bg-ink ${focusBorder ?? "border-gate-dim"}`,
      header: "border-gate-dim/60",
      footer: "text-gate-dim",
    };
  }
  if (retry) {
    return {
      // Pill shell — silhouette + small header mark only.
      shell: `rounded-[1.75rem] bg-ink ${focusBorder ?? "border-rework-dim"}`,
      header: "border-rework-dim/60 rounded-t-[1.75rem]",
      footer: "text-rework-dim",
    };
  }
  if (entry || exit) {
    return {
      shell: `bg-ink border-dashed ${focusBorder ?? "border-signal-dim"}`,
      header: "border-signal-dim bg-signal/10 tracking-[0.08em] uppercase",
      footer: "text-muted",
    };
  }
  if (execute) {
    return {
      // Double rule marks a node that hands off to a whole workflow.
      shell: `bg-surface border-double border-[3px] ${focusBorder ?? "border-signal-dim"}`,
      header: face === "running" ? "border-signal/40 bg-signal/10" : "border-signal-dim/60",
      footer: "text-muted",
    };
  }
  return {
    shell: `bg-surface ${focusBorder ?? "border-line"}`,
    header:
      face === "running"
        ? "border-signal/40 bg-signal/10"
        : face === "succeeded"
          ? "border-signal-dim/40"
          : "border-line",
    footer: "text-muted",
  };
};

const RunningMark = () => (
  <span
    aria-hidden
    className="size-2 shrink-0 rounded-full bg-signal animate-orchestraion-pulse"
  />
);

const SucceededMark = () => (
  <svg
    aria-hidden
    viewBox="0 0 16 16"
    className="h-3.5 w-3.5 shrink-0 text-signal-dim"
  >
    <path
      d="M3.5 8.5 6.5 11.5 12.5 4.5"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.5"
      strokeLinecap="round"
      strokeLinejoin="round"
    />
  </svg>
);

const GateMark = () => (
  <svg
    aria-hidden
    viewBox="0 0 16 16"
    className="h-3.5 w-3.5 shrink-0 text-gate-dim"
  >
    <path d="M3 2v12M13 2v12M3 4h10M3 12h10" fill="none" stroke="currentColor" strokeWidth="1.5" />
    <path d="M6 6h4v4H6z" fill="currentColor" opacity="0.35" />
  </svg>
);

const ExecuteMark = () => (
  <svg
    aria-hidden
    viewBox="0 0 16 16"
    className="h-3.5 w-3.5 shrink-0 text-signal-dim"
  >
    <rect x="2" y="3" width="8" height="10" fill="none" stroke="currentColor" strokeWidth="1.5" />
    <path d="M8 8h6M11.5 5.5 14 8l-2.5 2.5" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round" />
  </svg>
);

const RetryMark = () => (
  <svg
    aria-hidden
    viewBox="0 0 16 16"
    className="h-3.5 w-3.5 shrink-0 text-rework-dim"
  >
    <path
      d="M4 7a4 4 0 1 1 1.4 3"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.5"
      strokeLinecap="round"
    />
    <path d="M3.5 4.5v3h3" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round" />
  </svg>
);

const bezier = (x1: number, y1: number, x2: number, y2: number): string => {
  const dx = Math.max(40, Math.abs(x2 - x1) * 0.45);
  // Forward edges keep a flat horizontal cubic. Back-edges (cycles) climb to a
  // peak above the midpoint with horizontal handles at both ports so the loop
  // leaves and enters flat instead of shooting near-vertical.
  if (x2 >= x1) {
    return `M ${x1} ${y1} C ${x1 + dx} ${y1}, ${x2 - dx} ${y2}, ${x2} ${y2}`;
  }
  const midX = (x1 + x2) / 2;
  const midY = (y1 + y2) / 2;
  const lift = Math.max(80, Math.abs(x2 - x1) * 0.5);
  const peakY = midY - lift;
  return `M ${x1} ${y1} C ${x1 + dx} ${y1}, ${midX + dx} ${peakY}, ${midX} ${peakY} C ${midX - dx} ${peakY}, ${x2 - dx} ${y2}, ${x2} ${y2}`;
};
