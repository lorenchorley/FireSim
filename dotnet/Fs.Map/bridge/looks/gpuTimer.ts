/** Time on the graphics card for the parts of a frame (EXT_disjoint_timer_query_webgl2). Without the extension every time is null. */
interface TimerExt {
  TIME_ELAPSED_EXT: number;
  GPU_DISJOINT_EXT: number;
}

export class GpuTimer {
  private readonly ext: TimerExt | null;
  private readonly free: WebGLQuery[] = [];
  private readonly waiting: { part: string; query: WebGLQuery }[] = [];
  private readonly mean = new Map<string, number>();
  private open = false;

  constructor(private readonly gl: WebGL2RenderingContext) {
    this.ext = gl.getExtension('EXT_disjoint_timer_query_webgl2') as TimerExt | null;
  }

  get available(): boolean {
    return this.ext !== null;
  }

  /** Runs `draw`; its time is known a few frames later. Parts are not nested. */
  time(part: string, draw: () => void): void {
    const { gl, ext } = this;
    if (!ext || this.open || this.waiting.length > 24) return draw();
    const query = this.free.pop() ?? gl.createQuery();
    if (!query) return draw();
    this.open = true;
    gl.beginQuery(ext.TIME_ELAPSED_EXT, query);
    try {
      draw();
    } finally {
      gl.endQuery(ext.TIME_ELAPSED_EXT);
      this.open = false;
      this.waiting.push({ part, query });
    }
  }

  /** Reads the finished times; call once a frame. */
  collect(): void {
    const { gl, ext } = this;
    if (!ext || this.waiting.length === 0) return;
    const disjoint = gl.getParameter(ext.GPU_DISJOINT_EXT) as boolean;
    while (this.waiting.length > 0) {
      const { part, query } = this.waiting[0]!;
      if (!disjoint && !gl.getQueryParameter(query, gl.QUERY_RESULT_AVAILABLE)) return;
      if (!disjoint) {
        const ms = (gl.getQueryParameter(query, gl.QUERY_RESULT) as number) / 1e6;
        const old = this.mean.get(part);
        this.mean.set(part, old === undefined ? ms : old + (ms - old) * 0.1);
      }
      this.waiting.shift();
      this.free.push(query);
    }
  }

  /** Smoothed time of a part (ms), null when it was not measured. */
  ms(part: string): number | null {
    return this.mean.get(part) ?? null;
  }

  /** Forget the times of parts that are no longer drawn. */
  reset(): void {
    this.mean.clear();
  }

  dispose(): void {
    for (const q of [...this.free, ...this.waiting.map((w) => w.query)]) this.gl.deleteQuery(q);
    this.free.length = this.waiting.length = 0;
  }
}
