/**
 * ui-smoke.mjs
 *
 * Drives the real SPA in a real browser against the real stack:
 *
 *   1. load  http://localhost:8080  -> guard redirects to /login
 *   2. type the demo credentials and submit
 *   3. assert we land on /dashboard with KPI cards rendered
 *   4. navigate to /users and assert the table is filled from GET /api/users
 *   5. sign out and assert we are bounced back to /login
 *   6. fail on ANY console error or CSP violation collected along the way
 *
 * Speaks Chrome DevTools Protocol over the WebSocket that Node 22 ships natively, so this
 * needs no puppeteer, no playwright, and no npm install.
 *
 *   node build/probes/ui-smoke.mjs
 */
import { execFileSync, spawn } from 'node:child_process';
import { existsSync, mkdirSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { setTimeout as sleep } from 'node:timers/promises';

const WEB = 'http://localhost:8080';
const PORT = 9333;

const REPO_ROOT = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const SHOT_DIR = join(REPO_ROOT, 'docs', 'screenshots');

const CHROME = [
  'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe',
  'C:\\Program Files (x86)\\Google\\Chrome\\Application\\chrome.exe',
  '/usr/bin/google-chrome',
].find((p) => existsSync(p));

if (!CHROME) {
  console.error('Chrome not found.');
  process.exit(1);
}

let failures = 0;
const consoleErrors = [];

/**
 * Set when the gateway throttles us and we wait the window out. The browser logs that 429 as a
 * network console error, which is correct and expected - we caused it. Tolerating it here is
 * narrow: only a 429 on the login endpoint, and only when we actually observed a throttle.
 * CSP violations and JavaScript exceptions remain hard failures.
 */
let wasThrottled = false;

const check = (ok, label, detail = '') => {
  console.log(`  ${ok ? '[pass]' : '[FAIL]'} ${label}${ok ? '' : `  ${detail}`}`);
  if (!ok) failures++;
};

/**
 * The developer's own SQL Server. There is no SQL Server container.
 *
 * `.\SQLEXPRESS` rather than a machine name: the local instance is reachable that way on ANY
 * machine, and hard-coding a hostname makes this probe fail for the next person who clones the
 * repository. Override with SMARTERP_SQL_INSTANCE for a named or remote instance.
 */
const SQL_INSTANCE = process.env.SMARTERP_SQL_INSTANCE ?? '.\\SQLEXPRESS';
const SQL_DATABASE = process.env.SMARTERP_SQL_DATABASE ?? 'Erp';

/**
 * Clears account lockouts before the run.
 *
 * auth-flow.ps1 deliberately locks `employee` to prove the lockout works, and a lockout lasts
 * fifteen minutes. Running that probe and then this one made this one hang on
 * "timed out waiting for employee reaches the dashboard" - a failure message that says nothing
 * about the actual cause. The two probes share database state; each resets what it depends on.
 *
 * Runs on the host with Windows authentication, so no credential is read from .env.
 *
 * The sqlcmd flags are not decoration:
 *   -b  otherwise sqlcmd exits 0 on a T-SQL error and a broken reset reports success
 *   -I  QUOTED_IDENTIFIER ON, required for DML on a table with a filtered index. auth.Users has three.
 */
function resetLockouts() {
  try {
    execFileSync('sqlcmd', [
      '-S', SQL_INSTANCE, '-E', '-C', '-b', '-I',
      '-d', SQL_DATABASE,
      '-Q', 'UPDATE auth.Users SET FailedLoginAttempts = 0, LockoutEndsAtUtc = NULL;',
    ], { stdio: 'pipe' });
    console.log('         account lockouts cleared');
  } catch (error) {
    const detail = error.stdout?.toString().trim() || error.stderr?.toString().trim() || error.message;
    console.log(`  [FAIL] could not clear lockouts: ${detail}`);
    failures++;
  }
}

// ---------------------------------------------------------------------------- CDP plumbing
let nextId = 1;
const pending = new Map();
const listeners = [];

function send(ws, method, params = {}, sessionId) {
  const id = nextId++;
  ws.send(JSON.stringify({ id, method, params, sessionId }));
  return new Promise((resolve, reject) => {
    pending.set(id, { resolve, reject });
    setTimeout(() => {
      if (pending.delete(id)) reject(new Error(`${method} timed out`));
    }, 30_000);
  });
}

/** Polls an expression in the page until it is truthy, or gives up. */
async function waitFor(ws, sessionId, expression, label, timeoutMs = 15_000) {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    const { result } = await send(ws, 'Runtime.evaluate', { expression, returnByValue: true }, sessionId);
    if (result.value) return result.value;
    await sleep(250);
  }
  throw new Error(`timed out waiting for ${label}`);
}

async function evaluate(ws, sessionId, expression) {
  const { result, exceptionDetails } = await send(
    ws,
    'Runtime.evaluate',
    { expression, returnByValue: true, awaitPromise: true },
    sessionId,
  );
  if (exceptionDetails) throw new Error(exceptionDetails.text ?? 'evaluate threw');
  return result.value;
}

/**
 * Writes a PNG into docs/screenshots.
 *
 * These are the "expected UI" deliverable, and they are generated rather than hand-captured on
 * purpose: a screenshot pasted into a README rots the moment someone changes a colour, and
 * nobody notices. These are regenerated by the same run that asserts the page is correct.
 */
async function shot(ws, sessionId, name) {
  await sleep(500); // let Material's ripple and menu animations settle
  const { data } = await send(ws, 'Page.captureScreenshot', { format: 'png' }, sessionId);
  mkdirSync(SHOT_DIR, { recursive: true });
  const file = join(SHOT_DIR, `${name}.png`);
  writeFileSync(file, Buffer.from(data, 'base64'));
  console.log(`         saved docs/screenshots/${name}.png`);
}

/**
 * Forces a theme and waits for it to take effect.
 *
 * The toggle button is not enough: ThemeService persists the choice to localStorage, so a second
 * run of this probe starts in whatever theme the first one left behind. That silently produced a
 * file called `02-dashboard-light.png` containing a dark screenshot, and a `theme toggles` check
 * that passed for the wrong reason. Screenshots must be deterministic or they are decoration.
 */
async function setTheme(ws, sessionId, mode, waitSelector = '.stat-grid .stat') {
  await evaluate(ws, sessionId, `localStorage.setItem('smarterp.theme', '${mode}'); true`);
  await send(ws, 'Page.reload', {}, sessionId);
  await waitFor(
    ws,
    sessionId,
    `document.documentElement.getAttribute('data-theme') === '${mode}'`,
    `data-theme=${mode}`,
  );
  await waitFor(ws, sessionId, `!!document.querySelector('${waitSelector}')`, `${waitSelector} re-render`);
}

async function attemptSignIn(ws, sessionId, userName) {
  await evaluate(ws, sessionId, `
    (() => {
      const setValue = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set;
      const type = (selector, value) => {
        const el = document.querySelector(selector);
        setValue.call(el, value);
        el.dispatchEvent(new Event('input', { bubbles: true }));
      };
      type('input[formcontrolname="userNameOrEmail"]', ${JSON.stringify(userName)});
      type('input[formcontrolname="password"]', 'SmartERP@2026');
      document.querySelector('button[type="submit"]').click();
      return true;
    })()
  `);

  // Wait for EITHER outcome, then report which. Waiting only for success turns "account is
  // locked" into "timed out waiting for the dashboard", a message that sends the next person
  // looking in entirely the wrong place. Read the <span>, not the whole banner - the banner
  // also contains an inline <svg> icon.
  const deadline = Date.now() + 20_000;
  while (Date.now() < deadline) {
    const state = await evaluate(ws, sessionId, `
      ({
        path: location.pathname,
        error: document.querySelector('.alert span')?.textContent?.trim() ?? null
      })
    `);
    if (state.path === '/dashboard') return { ok: true };
    if (state.error) return { ok: false, error: state.error };
    await sleep(250);
  }
  return { ok: false, error: 'no navigation and no error message' };
}

/**
 * Signs in, tolerating the gateway's rate limiter.
 *
 * /api/auth/* is capped at 10 requests per minute per IP. auth-flow.ps1 deliberately exhausts that
 * bucket to prove it works, so running the two probes back to back leaves this one throttled. The
 * limiter is a fixed window, so waiting it out is the whole remedy.
 *
 * Retries TWICE, not once. A single retry is not enough: the retry consumes a permit itself, and
 * if the window boundary falls unluckily it is throttled again - which threw an unhandled error
 * and produced no test summary at all, so the run looked like a crash rather than a wait.
 *
 * Do NOT "fix" this by raising the limit. It is the only thing standing between an attacker and a
 * password spray across every account, which per-account lockout cannot stop.
 */
async function signIn(ws, sessionId, userName) {
  const maxThrottleRetries = 2;

  for (let attemptNumber = 0; ; attemptNumber++) {
    const attempt = await attemptSignIn(ws, sessionId, userName);
    if (attempt.ok) return;

    const throttled = /too many/i.test(attempt.error);
    if (!throttled || attemptNumber >= maxThrottleRetries) {
      throw new Error(`sign-in as ${userName} was refused: ${attempt.error}`);
    }

    wasThrottled = true;
    console.log(
      `         throttled by the gateway ("${attempt.error}") - waiting out the window ` +
      `(${attemptNumber + 1}/${maxThrottleRetries})`,
    );
    await sleep(62_000);
  }
}

// ---------------------------------------------------------------------------- main
const chrome = spawn(CHROME, [
  '--headless=new',
  '--disable-gpu',
  '--no-first-run',
  '--no-default-browser-check',
  `--remote-debugging-port=${PORT}`,
  '--user-data-dir=' + process.env.TEMP + '\\smarterp-ui-smoke',
  'about:blank',
], { stdio: 'ignore' });

process.on('exit', () => chrome.kill());

// Wait for the debugging endpoint to come up.
let version;
for (let i = 0; i < 40 && !version; i++) {
  try {
    version = await (await fetch(`http://127.0.0.1:${PORT}/json/version`)).json();
  } catch {
    await sleep(250);
  }
}
if (!version) {
  console.error('Chrome debugging endpoint never came up.');
  process.exit(1);
}

const ws = new WebSocket(version.webSocketDebuggerUrl);
await new Promise((resolve, reject) => {
  ws.addEventListener('open', resolve, { once: true });
  ws.addEventListener('error', reject, { once: true });
});

ws.addEventListener('message', (event) => {
  const msg = JSON.parse(event.data);
  if (msg.id && pending.has(msg.id)) {
    const { resolve, reject } = pending.get(msg.id);
    pending.delete(msg.id);
    msg.error ? reject(new Error(msg.error.message)) : resolve(msg.result);
    return;
  }
  listeners.forEach((fn) => fn(msg));
});

// Attach to a fresh tab.
const { targetId } = await send(ws, 'Target.createTarget', { url: 'about:blank' });
const { sessionId } = await send(ws, 'Target.attachToTarget', { targetId, flatten: true });

await send(ws, 'Page.enable', {}, sessionId);
await send(ws, 'Runtime.enable', {}, sessionId);
await send(ws, 'Log.enable', {}, sessionId);

// A fixed viewport, so the screenshots are reproducible and the sidebar is in its desktop
// layout rather than the mobile drawer (which kicks in below 1024px).
await send(ws, 'Emulation.setDeviceMetricsOverride', {
  width: 1440, height: 900, deviceScaleFactor: 1, mobile: false,
}, sessionId);

// Console errors and CSP violations both surface here. A CSP violation is silent in the UI
// and fatal in production - the font never loads, the XHR never fires - so it must fail the build.
listeners.push((msg) => {
  if (msg.method === 'Log.entryAdded' && msg.params.entry.level === 'error') {
    const { source, text, url, lineNumber } = msg.params.entry;
    const where = url ? ` (${url}${lineNumber != null ? `:${lineNumber}` : ''})` : '';
    consoleErrors.push(`[${source}] ${text}${where}`);
  }
  if (msg.method === 'Runtime.exceptionThrown') {
    consoleErrors.push(`[exception] ${msg.params.exceptionDetails.text}`);
  }
});

console.log('');
console.log('=== 0. Reset =============================================');
resetLockouts();

// Wipe any token, theme or sidebar preference a previous run persisted. Without this the probe
// is not idempotent: it inherits a signed-in session and whatever theme it last left behind.
await send(ws, 'Page.navigate', { url: WEB }, sessionId);
await sleep(1200);
await evaluate(ws, sessionId, `localStorage.clear(); sessionStorage.clear(); true`);
console.log('         localStorage cleared');

console.log('');
console.log('=== 1. Unauthenticated visit redirects to /login ===========');
await send(ws, 'Page.navigate', { url: `${WEB}/dashboard` }, sessionId);
await waitFor(ws, sessionId, `!!document.querySelector('app-login')`, 'login component');
const urlAfterGuard = await evaluate(ws, sessionId, 'location.pathname');
check(urlAfterGuard === '/login', 'authGuard redirects /dashboard -> /login', `got ${urlAfterGuard}`);
check(
  await evaluate(ws, sessionId, `!!document.querySelector('input[formcontrolname="userNameOrEmail"]')`),
  'the sign-in form is rendered',
);

// The split-panel design: brand panel, illustration, social buttons, dynamic copyright.
check(await evaluate(ws, sessionId, `!!document.querySelector('.panel__art svg')`), 'brand panel illustration renders');
check(
  await evaluate(ws, sessionId, `document.querySelectorAll('.social__btn').length === 2`),
  'Google and Microsoft buttons render',
);

// The mockup says "© 2024". Shipping a frozen year is a bug, not fidelity.
const footer = await evaluate(ws, sessionId, `document.querySelector('.form-panel__footer')?.textContent?.trim()`);
check(footer?.includes(String(new Date().getFullYear())), 'copyright year is bound, not hard-coded', footer);

// Screenshot BEFORE provoking the toast, or the deliverable ships with a snackbar sitting over
// the card. The artefact must show the page, not the test poking at it.
await shot(ws, sessionId, '01-login');

// Rendered exactly as designed, but honest on interaction: there is no OAuth in Identity.
await evaluate(ws, sessionId, `document.querySelectorAll('.social__btn')[0].click()`);
await sleep(600);
const toast = await evaluate(ws, sessionId, `document.querySelector('.mat-mdc-snack-bar-label')?.textContent?.trim() ?? ''`);
check(/not configured/i.test(toast), 'Google button says it is not configured rather than doing nothing', toast);

// Dismiss it, so it does not linger over the next assertion or the next screenshot.
await evaluate(ws, sessionId, `
  Array.from(document.querySelectorAll('.mat-mdc-snack-bar-action button, .mdc-snackbar__actions button'))
    .find(b => /dismiss/i.test(b.textContent))?.click()
`);
await sleep(400);

// Dark theme on the login page. The navy brand panel is a FIXED surface - it must not follow the
// theme, exactly like the collapsed sidebar rail - while the form panel must.
await setTheme(ws, sessionId, 'dark', 'app-login');
const panelBg = await evaluate(
  ws,
  sessionId,
  `getComputedStyle(document.querySelector('.panel')).backgroundImage`,
);
check(/11, 26, 63/.test(panelBg), 'brand panel keeps its navy gradient in dark theme', panelBg.slice(0, 60));
check(
  await evaluate(ws, sessionId, `getComputedStyle(document.querySelector('.form-panel')).backgroundColor !== 'rgb(255, 255, 255)'`),
  'form panel follows the dark theme',
);
await shot(ws, sessionId, '06-login-dark');
await setTheme(ws, sessionId, 'light', 'app-login');

console.log('');
console.log('=== 2. Sign in with the seeded admin ======================');
await signIn(ws, sessionId, 'admin');

await waitFor(ws, sessionId, `location.pathname === '/dashboard'`, 'navigation to /dashboard', 20_000);
check(true, 'login succeeds and routes to /dashboard');

// The dashboard now shows REAL figures from the live HR service, not fabricated KPIs. The summary
// loads asynchronously - skeleton cards render first - so wait for the real value, not just the
// four .stat elements (which the loading skeletons also are).
const firstStat = await waitFor(
  ws, sessionId,
  `(() => { const el = document.querySelector('.stat:not(.stat--loading) .stat__value'); return el ? el.textContent.trim() : ''; })()`,
  'live stat value from the HR summary',
);
console.log(`         Total Employees: ${firstStat}`);
check(
  await evaluate(ws, sessionId, `document.querySelectorAll('.stat:not(.stat--loading) .stat__value').length === 4`),
  'four live stat cards render from the HR summary',
);
check(firstStat === '10', 'Total Employees shows the real seeded count (10)', firstStat);
check(
  await evaluate(ws, sessionId, `!!document.querySelector('.stat__live')`),
  'live cards carry a "Live" badge',
);

// The old fabricated "sample data" banner and fake KPI cards are gone.
check(
  await evaluate(ws, sessionId, `!document.querySelector('.sample-banner') && !document.querySelector('.kpi__value')`),
  'no fabricated sample-data banner or fake KPI figures remain',
);
check(
  await evaluate(ws, sessionId, `document.querySelectorAll('.module-tile').length === 4`, 'pending-module tiles'),
  'unbuilt modules are named honestly, not faked (4 "Coming soon" tiles)',
);

// Angular's inlineCritical defers the real stylesheet as media="print" and promotes it with an
// inline onload handler that our CSP blocks. If it is ever re-enabled, the link stays print-only
// and the Material theme never applies - while the page still looks roughly right.
const printOnly = await evaluate(
  ws,
  sessionId,
  `Array.from(document.querySelectorAll('link[rel="stylesheet"]')).some(l => l.media === 'print')`,
);
check(!printOnly, 'no stylesheet is left stuck at media="print" (inlineCritical is off)');

// The whole point of the global stylesheet: if it did not apply, the card has no background.
const cardBg = await evaluate(
  ws,
  sessionId,
  `(() => { const el = document.querySelector('.panel'); return el ? getComputedStyle(el).borderRadius : ''; })()`,
);
check(cardBg === '12px', 'global stylesheet applied (.erp-card radius = 12px)', `got "${cardBg}"`);

const navLabels = await evaluate(
  ws,
  sessionId,
  `Array.from(document.querySelectorAll('.nav__label')).map(e => e.textContent.trim())`,
);
console.log(`         sidebar groups (${navLabels.length}): ${navLabels.join(', ')}`);
check(navLabels.includes('User Management'), 'admin sees the User Management group');
check(
  navLabels.includes('Human Resources') && navLabels.includes('Inventory') && navLabels.includes('Finance'),
  'admin sees the full module structure, not a two-item stub',
  `${navLabels.length} groups`,
);

await setTheme(ws, sessionId, 'light');
await shot(ws, sessionId, '02-dashboard-light');

console.log('');
console.log('=== 3. Users screen loads from the real API ===============');
// Users now lives under the "User Management" accordion group. Expand it, then click the child -
// this exercises the accordion as well as the navigation.
await evaluate(ws, sessionId, `
  Array.from(document.querySelectorAll('.nav__row'))
    .find(b => b.textContent.includes('User Management'))?.click()
`);
await sleep(300);
await evaluate(ws, sessionId, `
  Array.from(document.querySelectorAll('.nav__child'))
    .find(a => a.textContent.trim() === 'Users')?.click()
`);
await waitFor(ws, sessionId, `location.pathname === '/users'`, 'navigation to /users');

const rowCount = await waitFor(
  ws,
  sessionId,
  `(() => { const n = document.querySelectorAll('.data-table tbody tr').length; return n >= 5 ? n : 0; })()`,
  'user rows',
);
check(rowCount === 5, 'GET /api/users returned the 5 seeded users', `rows=${rowCount}`);

const firstUser = await evaluate(ws, sessionId, `document.querySelector('.data-table tbody tr .cell-mono')?.textContent?.trim()`);
check(firstUser === 'admin', 'first row is admin (sorted by userName)', firstUser);

check(
  await evaluate(ws, sessionId, `!!document.querySelector('.erp-status-pill--success')`),
  'status pills render',
);
await shot(ws, sessionId, '03-users');

console.log('');
console.log('=== 3b. HR Employees screen loads from the real API =======');
await send(ws, 'Page.navigate', { url: `${WEB}/hr/employees` }, sessionId);
const empRows = await waitFor(
  ws, sessionId,
  `(() => { const n = document.querySelectorAll('.data-table tbody tr').length; return n >= 10 ? n : 0; })()`,
  'employee rows',
);
check(empRows === 10, 'GET /api/employees rendered the 10 seeded employees', `rows=${empRows}`);
// en-IN lakh grouping: Priya Nair earns 120000, which must render ₹1,20,000 (2,2,3 grouping),
// NOT ₹120,000. This is the whole point of registering the en-IN locale.
const salaries = await evaluate(ws, sessionId, `[...document.querySelectorAll('.cell-numeric')].map(td => td.textContent.trim())`);
check(salaries.some((s) => s.includes('₹')), 'salary column renders in ₹', salaries.slice(0, 3).join(' '));
check(salaries.some((s) => s.includes('1,20,000')), 'en-IN lakh grouping (₹1,20,000, not ₹120,000)', salaries.find((s) => s.includes('20,000')) ?? '');
check(
  await evaluate(ws, sessionId, `!!document.querySelector('.erp-status-pill--success')`),
  'employment-status pills render',
);
await shot(ws, sessionId, '07-hr-employees');

console.log('');
console.log('=== 3c. HR Departments screen loads =======================');
await send(ws, 'Page.navigate', { url: `${WEB}/organization/departments` }, sessionId);
const deptRows = await waitFor(
  ws, sessionId,
  `(() => { const n = document.querySelectorAll('.data-table tbody tr').length; return n >= 5 ? n : 0; })()`,
  'department rows',
);
check(deptRows === 5, 'GET /api/departments rendered the 5 seeded departments', `rows=${deptRows}`);
await shot(ws, sessionId, '08-hr-departments');

console.log('');
console.log('=== 3d. An unbuilt module still lands on Coming Soon =======');
// A route whose module is genuinely not built yet must land somewhere graceful, never a 404.
await send(ws, 'Page.navigate', { url: `${WEB}/hr/attendance` }, sessionId);
await waitFor(ws, sessionId, `!!document.querySelector('.soon__title')`, 'coming-soon page');
const soonTitle = await evaluate(ws, sessionId, `document.querySelector('.soon__title')?.textContent?.trim()`);
check(soonTitle === 'Attendance', 'unbuilt /hr/attendance renders the Coming Soon page for "Attendance"', soonTitle);

console.log('');
console.log('=== 4. Theme toggle flips data-theme ======================');
// Back to the dashboard, in a KNOWN light state, so the assertion below is not a coin flip.
await evaluate(ws, sessionId, `
  Array.from(document.querySelectorAll('.nav__row'))
    .find(a => a.textContent.includes('Dashboard'))?.click()
`);
await waitFor(ws, sessionId, `location.pathname === '/dashboard'`, 'back to dashboard');
await setTheme(ws, sessionId, 'light');

await evaluate(ws, sessionId, `
  Array.from(document.querySelectorAll('button'))
    .find(b => (b.getAttribute('aria-label') || '').includes('theme'))?.click()
`);
await sleep(400);
const after = await evaluate(ws, sessionId, `document.documentElement.getAttribute('data-theme')`);
check(after === 'dark', `light -> dark on toggle`, `got ${after}`);
check(
  await evaluate(ws, sessionId, `localStorage.getItem('smarterp.theme') === 'dark'`),
  'the choice is persisted to localStorage',
);
await shot(ws, sessionId, '04-dashboard-dark');

console.log('');
console.log('=== 5. Sign out ===========================================');
await evaluate(ws, sessionId, `
  Array.from(document.querySelectorAll('button'))
    .find(b => (b.getAttribute('aria-label') || '').includes('Account'))?.click()
`);
await sleep(600);
await evaluate(ws, sessionId, `
  Array.from(document.querySelectorAll('.mat-mdc-menu-item'))
    .find(b => b.textContent.includes('Sign out'))?.click()
`);
await waitFor(ws, sessionId, `location.pathname === '/login'`, 'redirect to /login after sign out');
check(true, 'sign out clears the session and returns to /login');
check(
  await evaluate(ws, sessionId, `localStorage.getItem('smarterp.accessToken') === null`),
  'the access token is removed from storage',
);

console.log('');
console.log('=== 6. "Remember me" actually does something ==============');
// Unchecked, the session must live in sessionStorage and die with the tab. A checkbox that
// changes nothing promises a security property it does not deliver, which is worse than having
// no checkbox at all.
await waitFor(ws, sessionId, `!!document.querySelector('app-login')`, 'login form');
await evaluate(ws, sessionId, `
  (() => {
    const box = document.querySelector('input[formcontrolname="rememberMe"]');
    if (box.checked) box.click();       // dispatches the events Angular's value accessor listens for
    return box.checked === false;
  })()
`);
await signIn(ws, sessionId, 'admin');

check(
  await evaluate(ws, sessionId, `sessionStorage.getItem('smarterp.accessToken') !== null`),
  'unchecked -> token is in sessionStorage',
);
check(
  await evaluate(ws, sessionId, `localStorage.getItem('smarterp.accessToken') === null`),
  'unchecked -> token is NOT in localStorage',
);

// Sign out again and leave the box checked, which is the default the next section relies on.
await evaluate(ws, sessionId, `
  Array.from(document.querySelectorAll('button'))
    .find(b => (b.getAttribute('aria-label') || '').includes('Account'))?.click()
`);
await sleep(600);
await evaluate(ws, sessionId, `
  Array.from(document.querySelectorAll('.mat-mdc-menu-item'))
    .find(b => b.textContent.includes('Sign out'))?.click()
`);
await waitFor(ws, sessionId, `location.pathname === '/login'`, 'back at /login');
check(
  await evaluate(ws, sessionId, `sessionStorage.getItem('smarterp.accessToken') === null`),
  'sign out clears sessionStorage too',
);

console.log('');
console.log('=== 7. Role-based access as `employee` ====================');
// The sidebar hides what the user cannot reach, the guard blocks the route, and the server
// refuses the request. Three layers, and only the last one is a security control - so this
// checks the guard actually redirects rather than rendering an empty screen.
await waitFor(ws, sessionId, `!!document.querySelector('app-login')`, 'login form');
await signIn(ws, sessionId, 'employee');
await waitFor(ws, sessionId, `location.pathname === '/dashboard'`, 'employee reaches the dashboard');
check(true, 'employee signs in');

const employeeNav = await evaluate(
  ws,
  sessionId,
  `Array.from(document.querySelectorAll('.nav__label')).map(e => e.textContent.trim())`,
);
console.log(`         sidebar groups: ${employeeNav.join(', ')}`);
check(!employeeNav.includes('User Management'), 'sidebar hides the admin-only User Management group from employee');
check(!employeeNav.includes('Settings'), 'sidebar hides Settings from employee');
check(employeeNav.includes('Dashboard'), 'employee still sees the Dashboard');

// Theme survives sign-out on purpose - it is a device preference, not session state - so force
// light here rather than inheriting `dark` from the toggle test.
await setTheme(ws, sessionId, 'light');
await shot(ws, sessionId, '05-dashboard-employee');

// Type the URL directly, as a curious user would.
await send(ws, 'Page.navigate', { url: `${WEB}/users` }, sessionId);
await sleep(2500);
const landedOn = await evaluate(ws, sessionId, `location.pathname`);
check(landedOn === '/dashboard', 'roleGuard bounces employee off /users back to /dashboard', `landed on ${landedOn}`);

console.log('');
console.log('=== 8. Console and CSP ====================================');

// A 429 on the login endpoint is an error we deliberately caused and then handled. Everything
// else - CSP violations, JS exceptions, failed asset loads - stays fatal.
const expectedThrottle = (entry) => wasThrottled && /429/.test(entry) && /api\/auth\/login/.test(entry);
const realErrors = consoleErrors.filter((entry) => !expectedThrottle(entry));

if (wasThrottled) {
  console.log('         (tolerating the 429 this run provoked on /api/auth/login)');
}

if (realErrors.length === 0) {
  check(true, 'no console errors and no CSP violations');
} else {
  check(false, 'console was clean', '');
  realErrors.slice(0, 8).forEach((e) => console.log(`         ${e}`));
}

console.log('');
console.log('===========================================================');
if (failures === 0) {
  console.log('ALL UI CHECKS PASSED');
}
chrome.kill();
process.exit(failures === 0 ? 0 : 1);
