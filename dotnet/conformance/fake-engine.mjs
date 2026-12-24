// A scripted engine for the server's own guards: it answers frames whose type starts with "conf:". The C# launcher has the
// same one (Launcher/Program.cs).
export function fakeEngines(say) {
  return (events) => {
    let ended = false;
    let linger = 0;
    const send = (header, body = new Uint8Array(0)) => {
      const json = Buffer.from(JSON.stringify(header));
      const start = Math.ceil((4 + json.length) / 8) * 8;
      const frame = new Uint8Array(start + body.length);
      new DataView(frame.buffer).setUint32(0, json.length, true);
      frame.set(json, 4);
      frame.set(body, start);
      events.frame(frame);
    };
    const data = (n) => send({ type: 'conf:data', data: { $ta: 'u8', o: 0, n } }, new Uint8Array(n));
    return {
      receive(bytes) {
        const size = bytes.byteLength;
        const view = new DataView(bytes.buffer, bytes.byteOffset, size);
        let m = null;
        try {
          m = JSON.parse(Buffer.from(bytes.subarray(4, 4 + view.getUint32(0, true))).toString());
        } catch {
          m = null;
        }
        if (m?.type === 'conf:data-please') for (let i = 0; i < (m.count ?? 1); i++) data(m.n);
        else if (m?.type === 'conf:linger') linger = m.ms; // the engine then takes this long to end
        else if (m?.type === 'conf:fail') events.failed('The simulation engine stopped: boom');
        else if (m?.type === 'conf:exit') events.exited();
        else if (m?.type === 'conf:note') events.note('a note\nwith a line break');
        else if (m?.type === 'conf:busy') {
          events.busy(true);
          setTimeout(() => !ended && events.busy(false), m.ms);
        } else send({ type: 'conf:size', bytes: size });
      },
      hold: (on) => say(`engine hold ${on}`),
      terminate: async () => {
        ended = true;
        if (linger) await new Promise((r) => setTimeout(r, linger));
        say('engine terminated');
      },
    };
  };
}
