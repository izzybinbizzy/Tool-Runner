// Tool Runner's extension inside Vortex, asked through its folder as the program asks it, on a stand-in for Vortex.
//   node --test src/Runner.Tests/vortex.test.js
const { test } = require('node:test');
const assert = require('node:assert');
const { EventEmitter } = require('node:events');
const Module = require('node:module');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const EXTENSION = path.join(__dirname, '..', 'Runner.Core', 'AddOn', 'vortex', 'index.js');

// a_deploy(vortex, callback, options): what Vortex does when it is told to deploy
function vortex(a_deploy) {
  const data = fs.mkdtempSync(path.join(os.tmpdir(), 'tool runner vortex '));
  const state = {
    session: { base: { toolsRunning: {} } },
    settings: { gameMode: { discovered: { skyrimse: { path: data } } } },
    persistent: { mods: { skyrimse: {} }, downloads: { files: {} } },
  };
  const changes = [];
  const asyncs = [];
  const v = {
    data, state, deploys: 0,
    set running(a_tools) {
      state.session.base.toolsRunning = a_tools;
      changes.filter((c) => c.at.join('.') === 'session.base.toolsRunning').forEach((c) => c.run());
    },
    didDeploy: () => Promise.all(asyncs.filter((a) => a.name === 'did-deploy').map((a) => a.run('profile', {}))),
  };
  const events = new EventEmitter();
  events.on('deploy-mods', (callback, profile, progress, options) => {
    v.deploys += 1;
    a_deploy(v, callback, options);
  });
  const api = {
    events, getState: () => state, sendNotification: () => undefined,
    onStateChange: (at, run) => changes.push({ at, run }), onAsync: (name, run) => asyncs.push({ name, run }),
  };
  const util = {
    getVortexPath: () => data,
    getSafe: (from, at, none) => at.reduce((o, k) => (o === undefined || o === null ? undefined : o[k]), from) ?? none,
    sortMods: async (game, mods) => mods,
    renderModName: (mod) => mod.id,
    Debouncer: class { schedule() {} },
  };
  const selectors = {
    activeProfile: () => ({ id: 'profile', name: 'Test' }), activeGameId: () => 'skyrimse',
    installPathForGame: () => data, downloadPathForGame: () => data,
  };
  const load = Module._load;
  Module._load = (name, ...rest) => (name === 'vortex-api' ? { actions: {}, selectors, util } : load(name, ...rest));
  delete require.cache[EXTENSION];
  require(EXTENSION).default({ registerAction: () => undefined, once: (run) => run(), api });
  Module._load = load;
  let asked = 0;
  v.ask = async (a_what) => {
    const id = `test${++asked}`;
    const folder = path.join(data, 'tool runner');
    fs.writeFileSync(path.join(folder, `ask ${id}.txt`), a_what);
    for (;;) {
      if (fs.existsSync(path.join(folder, `done ${id}.txt`))) {
        return fs.readFileSync(path.join(folder, `done ${id}.txt`), 'utf8').trim();
      }
      await new Promise((resolve) => setTimeout(resolve, 20));
    }
  };
  return v;
}

const goesThrough = async (v, callback) => { await v.didDeploy(); callback(null); };

test('a deploy that went through is said so', async () => {
  assert.strictEqual(await vortex(goesThrough).ask('deploy'), 'deployed');
});

test('a game just closed is waited out, as Vortex deploys nothing while it takes it for running', async () => {
  const v = vortex((a_v, callback) => (Object.keys(a_v.state.session.base.toolsRunning).length > 0 ? callback(null) : goesThrough(a_v, callback)));
  v.running = { 'skyrimse.exe': { pid: 1 } };
  setTimeout(() => { v.running = {}; }, 300);
  assert.strictEqual(await v.ask('deploy'), 'deployed');
  assert.strictEqual(v.deploys, 1);
});

test('Tool Runner started from the dashboard is told at once, with the way out', async () => {
  const v = vortex(goesThrough);
  fs.writeFileSync(path.join(v.data, 'tool runner', 'program.txt'), 'C:\\Tools\\Tool Runner.exe');
  v.running = { 'tool runner.exe': { pid: 1 } };
  const since = Date.now();
  assert.match(await v.ask('deploy'), /^not deployed: Tool Runner was started from Vortex's dashboard/);
  assert.ok(Date.now() - since < 5000);
  assert.strictEqual(v.deploys, 0);
});

test('a deploy Vortex skipped without a word is not called deployed', async () => {
  assert.match(await vortex((v, callback) => callback(null)).ask('deploy'), /^not deployed/);
});

test('files Vortex could not place are named', async () => {
  const v = vortex(goesThrough);
  v.state.session.mods = { deploymentFailures: { skyrimse: [{ source: 'Big Mod' }, { source: 'Big Mod' }, { source: 'Other' }] } };
  assert.strictEqual(await v.ask('deploy'), 'deployed but for 3 file(s) of Big Mod, Other');
});

test('a deploy that failed is told with its reason, which Vortex gives only when asked for it', async () => {
  const v = vortex((a_v, callback, options) => callback(options.failOnError ? new Error('the file is locked') : null));
  assert.strictEqual(await v.ask('deploy'), 'not deployed: the file is locked');
});

// (the extension looks at its folder for as long as Vortex runs)
test.after(() => setTimeout(() => process.exit(process.exitCode ?? 0), 100));
