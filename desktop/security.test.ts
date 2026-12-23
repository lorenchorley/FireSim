/**
 * The pairing code, its comparison, the limit on wrong ones and the origin check of the desktop host (contract 0.8.0 J, 3.2 and 5).
 */
import { describe, expect, it, vi } from 'vitest';

const timing = vi.hoisted(() => ({ calls: [] as [number, number][] }));
vi.mock('node:crypto', async (importOriginal) => {
  const real = await importOriginal<typeof import('node:crypto')>();
  return {
    ...real,
    timingSafeEqual: (a: NodeJS.ArrayBufferView, b: NodeJS.ArrayBufferView): boolean => {
      timing.calls.push([a.byteLength, b.byteLength]);
      return real.timingSafeEqual(a, b);
    },
  };
});

import { addressKey, allowedHostNames, APP_ORIGINS, CODE_ALPHABET, CODE_LENGTH, codesMatch, FixedWindowCounter, generateCode, hostAllowed, limitKey, listedOrigin, LogLimiter, normaliseCode, normaliseHostName, normaliseOrigin, originAllowed, RateLimiter } from './security';

describe('pairing code', () => {
  it('is 8 characters of the alphabet without I, O, 0 and 1, from the random source', () => {
    expect(CODE_ALPHABET).toBe('ABCDEFGHJKLMNPQRSTUVWXYZ23456789');
    expect(CODE_ALPHABET).toHaveLength(32);
    const seen = new Set<string>();
    for (let i = 0; i < 2000; i++) {
      const c = generateCode();
      expect(c).toMatch(/^[ABCDEFGHJKLMNPQRSTUVWXYZ23456789]{8}$/);
      seen.add(c);
    }
    expect(seen.size).toBe(2000); // 32^8 codes: a repeat in 2000 would mean the source is not random
    expect(CODE_LENGTH).toBe(8);
  });

  it('takes each character from the picker, over the whole alphabet', () => {
    const asked: number[] = [];
    let i = 0;
    const code = generateCode((max) => {
      asked.push(max);
      return i++ * 4;
    });
    expect(asked).toEqual(Array(8).fill(32));
    expect(code).toBe([0, 4, 8, 12, 16, 20, 24, 28].map((k) => CODE_ALPHABET[k]).join(''));
  });

  it('is accepted as typed, in capitals or not, and refused when it cannot be a code', () => {
    expect(normaliseCode(' abcd2345 ')).toBe('ABCD2345');
    expect(normaliseCode('A'.repeat(32))).toBe('A'.repeat(32));
    for (const bad of ['', 'ABC', 'A'.repeat(33), 'ABCD 2345', 'ABCD-2345', 'ABCD234é', 5, null, undefined, {}, ['ABCD2345']]) expect(normaliseCode(bad), String(bad)).toBeNull();
  });
});

describe('codesMatch', () => {
  it('says yes to the code (as typed in either case) and no to everything else', () => {
    expect(codesMatch('ABCD2345', 'ABCD2345')).toBe(true);
    expect(codesMatch('abcd2345', 'ABCD2345')).toBe(true);
    for (const bad of ['ABCD2346', 'ABCD234', 'ABCD23456', '', 'ZZZZZZZZ', 'ABCD2345 ' + 'x', 5, null, undefined, ['ABCD2345']]) expect(codesMatch(bad, 'ABCD2345'), String(bad)).toBe(false);
  });

  it('compares in constant time: always timingSafeEqual on two digests of the same length, whatever was given', () => {
    timing.calls.length = 0;
    codesMatch('ABCD2345', 'ABCD2345');
    codesMatch('A', 'ABCD2345');
    codesMatch('A'.repeat(32), 'ABCD2345');
    codesMatch('not a code at all', 'ABCD2345');
    codesMatch(undefined, 'ABCD2345');
    expect(timing.calls).toHaveLength(5);
    for (const [a, b] of timing.calls) {
      expect(a).toBe(32);
      expect(b).toBe(32);
    }
  });
});

describe('origin check', () => {
  const host = '192.168.1.20:4300';
  it('accepts a page served by this host and a client with no Origin', () => {
    expect(originAllowed('http://192.168.1.20:4300', host)).toBe(true);
    expect(originAllowed('http://LOCALHOST:4300', 'localhost:4300')).toBe(true);
    expect(originAllowed('http://[::1]:4300', '[::1]:4300')).toBe(true);
    expect(originAllowed('https://desktop.local', 'desktop.local')).toBe(true); // default port: neither side names it
    expect(originAllowed(undefined, host)).toBe(true);
    expect(originAllowed(undefined, undefined)).toBe(true);
  });

  it('refuses a page from another host, another port, a file, a sandbox or nothing readable', () => {
    for (const origin of ['http://evil.example', 'http://192.168.1.20:4301', 'http://192.168.1.20', 'http://192.168.1.21:4300', 'null', 'file://', '', 'not a url', 'chrome-extension://abcdef', 'ws://192.168.1.20:4300', 'http://192.168.1.20:4300.evil.example', 'http://evil.example/192.168.1.20:4300']) {
      expect(originAllowed(origin, host), origin).toBe(false);
    }
    expect(originAllowed('http://192.168.1.20:4300', undefined)).toBe(false);
    expect(originAllowed('http://192.168.1.20:4300', '')).toBe(false);
  });
});

describe('origins the owner lists (--allow-origin, --allow-app)', () => {
  it('--allow-app is the Android and the iOS origin, exactly', () => {
    expect(APP_ORIGINS).toEqual(['https://localhost', 'capacitor://localhost']);
  });

  it('writes an origin the way a browser does: lower case, no default port, an IPv6 address compressed; null for anything that is not exactly scheme://host[:port]', () => {
    const ok: [string, string][] = [
      ['https://localhost', 'https://localhost'],
      ['capacitor://localhost', 'capacitor://localhost'],
      ['HTTPS://LocalHost', 'https://localhost'],
      ['http://192.168.1.20:4300', 'http://192.168.1.20:4300'],
      ['http://192.168.1.20:80', 'http://192.168.1.20'],
      ['https://desk.example:443', 'https://desk.example'],
      ['https://desk.example:8443', 'https://desk.example:8443'],
      ['http://localhost:4173', 'http://localhost:4173'],
      ['http://[::1]:4173', 'http://[::1]:4173'],
      ['http://[0:0:0:0:0:0:0:1]:4173', 'http://[::1]:4173'],
      ['http://[FD00::5]', 'http://[fd00::5]'],
      ['  https://localhost  ', 'https://localhost'],
    ];
    for (const [given, written] of ok) expect(normaliseOrigin(given), given).toBe(written);
    const bad = ['*', 'null', '', 'localhost', '//localhost', 'https://', 'https://localhost/', 'https://localhost/app', 'https://localhost?x=1', 'https://localhost#x', 'https://user@localhost', 'https://user:pw@localhost', 'https://local host', 'https://*.example', 'https://localhost:0', 'https://localhost:65536', 'https://localhost:99999', 'https://localhost:', 'ftp://localhost', 'file://', 'file:///tmp', 'ws://localhost', 'javascript://localhost', 'data:text/html,x', 'http://[not:ipv6]', 'http://[::1', 'http://-bad.example', 'x'.repeat(400), 5, null, undefined, {}, ['https://localhost']];
    for (const given of bad) expect(normaliseOrigin(given), String(given)).toBeNull();
  });

  const apps = ['https://localhost', 'capacitor://localhost', 'http://192.168.1.50:4173'];
  const host = '192.168.1.20:4300';

  it('accepts the page of a listed origin (in the case a browser writes it, or not) as well as the host\'s own page and a client with no Origin', () => {
    for (const origin of ['https://localhost', 'capacitor://localhost', 'http://192.168.1.50:4173', 'HTTPS://LOCALHOST', 'https://localhost:443']) expect(originAllowed(origin, host, apps), origin).toBe(true);
    expect(originAllowed('http://192.168.1.20:4300', host, apps)).toBe(true);
    expect(originAllowed(undefined, host, apps)).toBe(true);
    expect(originAllowed('https://localhost', undefined, apps)).toBe(true); // a listed origin does not depend on the Host header (the Host check is made on its own, before)
  });

  it('refuses every origin that is not listed and not the host\'s own: another port, another scheme, a name that merely starts or ends like a listed one, null, a file', () => {
    for (const origin of ['http://localhost', 'https://localhost:8443', 'https://localhost.evil.example', 'https://evil.example/https://localhost', 'https://xlocalhost', 'capacitor://localhost:80', 'capacitor://evil', 'ionic://localhost', 'http://192.168.1.50', 'http://192.168.1.50:4174', 'https://192.168.1.50:4173', 'null', 'file://', '', 'https://localhost/', 'https://user@localhost', '*']) {
      expect(originAllowed(origin, host, apps), origin).toBe(false);
    }
  });

  it('lists nothing by default: the app origins are refused unless the owner asks for them', () => {
    expect(originAllowed('https://localhost', host)).toBe(false);
    expect(originAllowed('capacitor://localhost', host, [])).toBe(false);
  });

  it('gives back the listed origin for Access-Control-Allow-Origin, and nothing for any other (never a wildcard)', () => {
    expect(listedOrigin('https://localhost', apps)).toBe('https://localhost');
    expect(listedOrigin('HTTPS://localhost:443', apps)).toBe('https://localhost');
    expect(listedOrigin('capacitor://localhost', apps)).toBe('capacitor://localhost');
    for (const origin of [undefined, '', 'null', 'https://evil.example', 'http://localhost', '*']) expect(listedOrigin(origin, apps), String(origin)).toBeNull();
    expect(listedOrigin('https://localhost', [])).toBeNull();
  });
});

describe('addressKey', () => {
  it('counts an IPv4-mapped IPv6 address as the IPv4 address', () => {
    expect(addressKey('::ffff:192.168.1.5')).toBe('192.168.1.5');
    expect(addressKey('::FFFF:10.0.0.1')).toBe('10.0.0.1');
    expect(addressKey('fe80::1')).toBe('fe80::1');
    expect(addressKey(undefined)).toBe('unknown');
  });
});

describe('limitKey', () => {
  /**
   * What:  the key of addresses that differ only in their last 64 bits, in several spellings.
   * Why:   a computer can take any address of its /64, and each new one would be five more guesses at the code.
   * ELI18: One computer can use many IPv6 addresses. The host counts them as one computer.
   */
  it('limitKey gives one key when addresses share an IPv6 /64', () => {
    // Arrange
    const same = ['2001:db8:1:2::2', '2001:db8:1:2:ffff:ffff:ffff:ffff', '2001:0db8:0001:0002:0:0:0:9', '2001:db8:1:2:a::'];
    // Act
    const keys = same.map(limitKey);
    // Assert
    expect(new Set([limitKey('2001:db8:1:2::1'), ...keys]).size).toBe(1);
    expect(limitKey('fe80::1%eth0')).toBe(limitKey('fe80::2'));
  });

  /**
   * What:  the keys of addresses in different IPv6 networks.
   * Why:   the wrong codes of a stranger would lock out the owner.
   * ELI18: Two computers are in two networks. The host counts each one by itself.
   */
  it('limitKey gives different keys when addresses are in different IPv6 /64s', () => {
    // Arrange
    const others = ['2001:db8:1:2::1', '2001:db8:1:3::1', '2001:db8::1', 'fe80::1', '::1'];
    // Act
    const keys = others.map(limitKey);
    // Assert
    expect(new Set(keys).size).toBe(others.length);
  });

  /**
   * What:  the key of IPv4 addresses, one of them written inside an IPv6 address.
   * Why:   two phones on the home network would share one count of wrong codes.
   * ELI18: Each IPv4 address is one computer. The host counts each one by itself.
   */
  it('limitKey gives the address itself when it is IPv4', () => {
    // Arrange
    const mapped = addressKey('::ffff:192.168.1.20');
    // Act
    const keys = [limitKey('192.168.1.20'), limitKey(mapped), limitKey('192.168.1.21'), limitKey(addressKey(undefined))];
    // Assert
    expect(keys).toEqual(['192.168.1.20', '192.168.1.20', '192.168.1.21', 'unknown']);
  });
});

describe('rate limit on wrong codes', () => {
  it('refuses an address for 60 s after its 5th wrong code, and only that address', () => {
    const r = new RateLimiter();
    for (let i = 1; i <= 4; i++) {
      expect(r.recordFailure('a', 1000 * i), `failure ${i}`).toBe(false);
      expect(r.isBlocked('a', 1000 * i)).toBe(false);
    }
    expect(r.recordFailure('a', 5000)).toBe(true);
    expect(r.isBlocked('a', 5000)).toBe(true);
    expect(r.isBlocked('a', 64_999)).toBe(true);
    expect(r.isBlocked('a', 65_000)).toBe(false);
    expect(r.isBlocked('b', 5000)).toBe(false);
  });

  it('starts counting again after the time is up', () => {
    const r = new RateLimiter();
    for (let i = 0; i < 5; i++) r.recordFailure('a', 0);
    expect(r.isBlocked('a', 59_999)).toBe(true);
    expect(r.recordFailure('a', 61_000)).toBe(false); // the first of a new count
    for (let i = 0; i < 3; i++) expect(r.recordFailure('a', 61_000)).toBe(false);
    expect(r.recordFailure('a', 61_000)).toBe(true);
  });

  it('a right code clears the count, but not a refusal already made', () => {
    const r = new RateLimiter();
    for (let i = 0; i < 4; i++) r.recordFailure('a', 0);
    r.recordSuccess('a', 0);
    for (let i = 0; i < 4; i++) expect(r.recordFailure('a', 1)).toBe(false);
    expect(r.recordFailure('a', 1)).toBe(true);
    r.recordSuccess('a', 2);
    expect(r.isBlocked('a', 2)).toBe(true);
  });

  it('forgets old wrong codes, and cannot be grown without bound by a flood of addresses', () => {
    const r = new RateLimiter({ capacity: 50 });
    for (let i = 0; i < 4; i++) r.recordFailure('a', 0);
    expect(r.recordFailure('a', 700_000)).toBe(false); // ten minutes on: that was the first of a new count
    for (let i = 0; i < 10_000; i++) r.recordFailure(`10.0.${i >> 8}.${i & 255}`, 1000 + i);
    expect(r.size).toBeLessThanOrEqual(50);
  });
});

describe('host allowlist (DNS rebinding)', () => {
  const names = allowedHostNames('Desk-PC', ['Station.lan', 'office.example.org']);

  it('accepts an IPv4 literal, a bracketed IPv6 literal, localhost, this computer and its .local name, and the --allow-host names, with or without a port, in any case', () => {
    for (const h of ['127.0.0.1', '127.0.0.1:4300', '192.168.1.20:4300', '10.0.0.5', '255.255.255.255:1', '[::1]', '[::1]:4300', '[fe80::1ff:fe23:4567:890a]:80', '[::ffff:192.168.1.5]:4300', 'localhost', 'localhost:4300', 'LOCALHOST:4300', 'desk-pc', 'Desk-PC:4300', 'desk-pc.local', 'DESK-PC.LOCAL:4300', 'station.lan:4300', 'office.example.org', 'Office.Example.Org:65535']) {
      expect(hostAllowed(h, names), h).toBe(true);
    }
  });

  it('refuses every other name, a name that only starts or ends like an allowed one, and a header that is not a host', () => {
    for (const h of [
      'attacker.example',
      'attacker.example:4300',
      '127.0.0.1.attacker.example:4300',
      'localhost.attacker.example',
      'attacker-localhost',
      'xlocalhost',
      'localhost.',
      'sub.localhost',
      'desk-pc.attacker.example',
      'desk-pc.local.attacker.example',
      'xdesk-pc.local',
      'station.lan.evil.example',
      'lan',
      '2130706433',
      '0x7f.0.0.1',
      '127.1',
      '256.1.1.1',
      '1.2.3.4.5',
      '[::1',
      '[attacker]',
      '[::1]x',
      '[::1]:99999',
      'localhost:99999',
      'localhost:',
      'localhost:abc',
      'localhost:4300:1',
      'user@localhost',
      'localhost@attacker.example',
      'localhost/x',
      'local host',
      'localhost\r\nX: y',
      '',
      ' ',
      'a'.repeat(300),
      undefined,
    ]) {
      expect(hostAllowed(h, names), String(h)).toBe(false);
    }
  });

  it('knows this computer under its name and name.local (not twice for a name that already ends in .local), and adds the extra names', () => {
    expect(allowedHostNames('Desk-PC')).toEqual(['desk-pc', 'desk-pc.local']);
    expect(allowedHostNames('mac.local')).toEqual(['mac.local']);
    expect(allowedHostNames('', ['A.b'])).toEqual(['a.b']);
    expect(allowedHostNames('x', ['x', 'X.local'])).toEqual(['x', 'x.local']);
    expect(hostAllowed('desk.example', allowedHostNames('vm'))).toBe(false);
    expect(hostAllowed('desk.example', allowedHostNames('vm', ['desk.example']))).toBe(true);
  });

  it('takes --allow-host names that are letters, digits, dots and hyphens', () => {
    expect(normaliseHostName(' Station.LAN ')).toBe('station.lan');
    for (const bad of ['', 'a b', 'a:4300', '[::1]', '-a', 'a-', '.a', 'a/b', 'a@b', 'a'.repeat(254), 5, null, undefined]) expect(normaliseHostName(bad), String(bad)).toBeNull();
  });
});

describe('FixedWindowCounter', () => {
  it('says exceeded from the event after the limit, within a window, and starts again with the next window', () => {
    const c = new FixedWindowCounter(3);
    expect([0, 10, 20, 30, 40].map((t) => c.exceeded(t))).toEqual([false, false, false, true, true]);
    expect(c.exceeded(999)).toBe(true);
    expect([1000, 1001, 1002].map((t) => c.exceeded(t))).toEqual([false, false, false]);
    expect(c.exceeded(1003)).toBe(true);
    expect(c.exceeded(2500)).toBe(false);
  });
});

describe('LogLimiter', () => {
  /**
   * What:  four lines offered to a limiter of two, and the count of the others after the window.
   * Why:   the log would grow without end, or say the same count again and again.
   * ELI18: The limiter lets two lines pass. It counts the other lines. It tells that number one time.
   */
  it('LogLimiter allows so many lines and tells the rest once when the window is over', () => {
    // Arrange
    const l = new LogLimiter(2, 1000);
    // Act
    const allowed = [0, 1, 2, 3].map((t) => l.allow(t));
    const told = [999, 1000, 1000].map((t) => l.leftOut(t));
    // Assert
    expect(allowed).toEqual([true, true, false, false]);
    expect(told).toEqual([0, 2, 0]);
  });
});
