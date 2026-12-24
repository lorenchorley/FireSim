/** Temporary trace (removed in the next commit). */
import { expect, test } from '@playwright/test';

test('trace the air tabs', async ({ page }) => {
  test.setTimeout(300_000);
  page.on('pageerror', (e) => console.log('PAGEERR', e.message));
  page.on('console', (m) => console.log('PAGE', m.type(), m.text().slice(0, 200)));
  await page.goto('/dev/panels?quality=low');
  await expect(page.getByTestId('dev-status')).toHaveText('Ready', { timeout: 120_000 });
  await page.getByTestId('tools-menu').click();
  const air = page.getByTestId('air-panel');
  await expect(air.getByTestId('slice-controls')).toBeVisible();
  const dump = async (label: string) => console.log('TRACE', label, await page.evaluate(() => JSON.stringify({
    off: [...document.querySelectorAll('[data-testid="slice-off"]')].map((b) => { const c: string[] = []; for (let e = b.parentElement; e && !e.classList.contains('slice-tool-body'); e = e.parentElement) c.push(`${e.className}${e.hidden ? '(hidden)' : ''}`); return c.join(' < '); }),
    body: [...document.querySelector('.slice-tool-body')!.children].map((e) => `${e.tagName}.${e.className}${(e as HTMLElement).hidden ? '(hidden)' : ''}[${e.getAttribute('data-testid')}]`),
  })));
  await dump('side first');
  await air.getByTestId('slice-tab-map').click();
  await expect(air.getByTestId('slice-map-tab')).toBeVisible();
  await page.waitForTimeout(3000);
  await dump('map');
  await air.getByTestId('slice-tab-side').click();
  await page.waitForTimeout(8000);
  await dump('side again');
});
