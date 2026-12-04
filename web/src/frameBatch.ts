/** One pending frame; flush on pointerup so the last movement is never lost. */
export function frameBatch(draw: () => void) {
  let frame: number | null = null;
  return {
    schedule() {
      if (frame !== null) return;
      frame = requestAnimationFrame(() => { frame = null; draw(); });
    },
    flush() {
      if (frame !== null) cancelAnimationFrame(frame);
      frame = null;
      draw();
    },
    cancel() {
      if (frame !== null) cancelAnimationFrame(frame);
      frame = null;
    }
  };
}
