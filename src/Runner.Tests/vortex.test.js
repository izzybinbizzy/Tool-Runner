// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
// Tool Runner's extension inside Vortex, asked through its folder as the program asks it, on a stand-in for Vortex.
//   node --test src/Runner.Tests/vortex.test.js
const { test } = require('node:test');
const assert = require('node:assert');
const { EventEmitter } = require('node:events');
const Module = require('node:module');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

// something that has to come: minutes, for a PC whose other programs leave this next to nothing
const SOON = 180000;

const EXTENSION = path.join(__dirname, '..', 'Runner.Core', 'AddOn', 'vortex', 'index.js');

// a_deploy(vortex, callback, options): what Vortex does when it is told to deploy
function vortex(a_deploy, a_left = {}) {
  const data = fs.mkdtempSync(path.join(os.tmpdir(), 'tool runner vortex '));
  // (what a run left in the folder before Vortex starts, and how many seconds ago)
  Object.entries(a_left).forEach(([name, [text, ago]]) => {
    fs.mkdirSync(path.join(data, 'tool runner'), { recursive: true });
    const file = path.join(data, 'tool runner', name);
    fs.writeFileSync(file, text);
    fs.utimesSync(file, Date.now() / 1000 - ago, Date.now() / 1000 - ago);
  });
  const state = {
    session: { base: { toolsRunning: {}, activity: { mods: [], plugins: [] } } },
    settings: { gameMode: { discovered: { skyrimse: { path: data } } }, plugins: { autoSort: false } },
    userlist: { plugins: [] },
    persistent: { mods: { skyrimse: {} }, downloads: { files: {} } },
  };
  const changes = [];
  const asyncs = [];
  const v = {
    data, state, deploys: 0, active: { id: 'profile', name: 'Test' }, switched: [],
    set running(a_tools) {
      state.session.base.toolsRunning = a_tools;
      changes.filter((c) => c.at.join('.') === 'session.base.toolsRunning').forEach((c) => c.run());
    },
    // one part of Vortex begins or ends to work on something (its session.base.activity)
    busy(a_part, a_what, a_on) {
      const was = state.session.base.activity;
      const now = { ...was, [a_part]: [...was[a_part].filter((w) => w !== a_what), ...(a_on ? [a_what] : [])] };
      state.session.base.activity = now;
      changes.filter((c) => c.at.join('.') === 'session.base.activity').forEach((c) => c.run(was, now));
    },
    rulesOf: (a_id) => (state.persistent.mods.skyrimse[a_id].rules || []).map((r) => `${r.type} ${r.reference.id}${r.comment === 'Tool Runner' ? '' : ' (theirs)'}`).sort(),
    didDeploy: () => Promise.all(asyncs.filter((a) => a.name === 'did-deploy').map((a) => a.run('profile', {}))),
  };
  const events = new EventEmitter();
  events.on('deploy-mods', (callback, profile, progress, options) => {
    v.deploys += 1;
    a_deploy(v, callback, options);
  });
  const api = {
    store: { dispatch: (a_action) => a_action() },
    events, getState: () => state, sendNotification: () => undefined,
    onStateChange: (at, run) => changes.push({ at, run }), onAsync: (name, run) => asyncs.push({ name, run }),
  };
  const util = {
    getVortexPath: () => data,
    getSafe: (from, at, none) => at.reduce((o, k) => (o === undefined || o === null ? undefined : o[k]), from) ?? none,
    findModByRef: (a_ref, a_mods) => Object.values(a_mods).find((m) => m.id === a_ref.id),
    batchDispatch: (a_store, a_actions) => {
      assert.ok(a_actions.length <= 1000, 'a longer list Vortex sends on later (util.ts, batchDispatch)');
      a_actions.forEach((a) => a_store.dispatch(a));
    },
    // (mod_management/util/sort.ts: a circle is an error that names the mods in it; v.hidden: rules of Vortex's own mod database)
    sortMods: async (game, mods) => {
      const before = new Map(mods.map((m) => [m.id, new Set((v.hidden || []).filter((h) => h[1] === m.id).map((h) => h[0]))]));
      mods.forEach((m) => (m.rules || []).filter((r) => before.has(r.reference.id))
        .forEach((r) => (r.type === 'after' ? before.get(m.id).add(r.reference.id) : before.get(r.reference.id).add(m.id))));
      const left = new Map(mods.map((m) => [m.id, m]));
      const order = [];
      for (;;) {
        const next = [...left.keys()].find((id) => ![...before.get(id)].some((b) => left.has(b)));
        if (next === undefined) {
          break;
        }
        order.push(left.get(next));
        left.delete(next);
      }
      if (left.size > 0) {
        throw Object.assign(new Error('Rules contain cycles'), { cycles: [[...left.keys()]] });
      }
      v.order = order.map((m) => m.id);
      return order;
    },
    renderModName: (mod) => mod.id,
    Debouncer: class { schedule() {} },
  };
  const selectors = {
    activeProfile: () => ({ ...v.active, modState: Object.fromEntries(Object.keys(state.persistent.mods.skyrimse).map((id) => [id, { enabled: true }])) }), activeGameId: () => 'skyrimse',
    installPathForGame: () => data, downloadPathForGame: () => data,
  };
  const rulesNow = (a_mod, a_rules) => { state.persistent.mods.skyrimse = { ...state.persistent.mods.skyrimse, [a_mod]: { ...state.persistent.mods.skyrimse[a_mod], rules: a_rules } }; };
  const plugins = { 'autosort-plugins': 0 };
  events.on('autosort-plugins', (manual, callback) => {
    plugins['autosort-plugins'] += 1;
    // (LOOT refuses a circle, here one with its own "Occlusion.esp after DynDOLOD.esp")
    const bad = (state.userlist.plugins.find((p) => p.name === 'dyndolod.esp') || { after: [] }).after.includes('occlusion.esp');
    callback(bad ? new Error('cyclic interaction') : null);
  });
  v.sortCalls = () => plugins['autosort-plugins'];
  // (gamebryo_plugin_management/reducers/userlist.ts)
  api.store.dispatch = (a_action) => {
    if (typeof a_action === 'function') {
      a_action();
      return;
    }
    const { pluginId, reference } = a_action.payload;
    let entry = state.userlist.plugins.find((p) => p.name.toUpperCase() === pluginId.toUpperCase());
    if (a_action.type === 'ADD_USERLIST_RULE') {
      if (!entry) {
        entry = { name: pluginId, after: [] };
        state.userlist.plugins.push(entry);
      }
      entry.after = [...new Set([...(entry.after || []), reference])];
    } else if (entry) {
      entry.after = (entry.after || []).filter((a) => a.toUpperCase() !== reference.toUpperCase());
    }
  };
  const actions = {
    addModRule: (game, mod, rule) => () => rulesNow(mod, [...(state.persistent.mods.skyrimse[mod].rules || []), rule]),
    forgetMod: () => () => undefined,
    removeMod: (game, mod) => () => { const { [mod]: gone, ...left } = state.persistent.mods.skyrimse; state.persistent.mods.skyrimse = left; },
    setModEnabled: (profile, mod, on) => () => v.switched.push([profile, mod, on]),
    removeModRule: (game, mod, rule) => () => rulesNow(mod, state.persistent.mods.skyrimse[mod].rules.filter((r) => r !== rule)),
  };
  const load = Module._load;
  Module._load = (name, ...rest) => (name === 'vortex-api' ? { actions, selectors, util } : load(name, ...rest));
  delete require.cache[EXTENSION];
  require(EXTENSION).default({ registerAction: () => undefined, once: (run) => run(), api });
  Module._load = load;
  let asked = 0;
  v.ask = async (a_what, a_profile = 'profile') => {
    const id = `test${++asked}`;
    const folder = path.join(data, 'tool runner');
    fs.writeFileSync(path.join(folder, `ask ${id}.txt`), `in ${a_profile}\n${a_what}`);
    for (const since = Date.now(); Date.now() - since < SOON;) {
      if (fs.existsSync(path.join(folder, `done ${id}.txt`))) {
        return fs.readFileSync(path.join(folder, `done ${id}.txt`), 'utf8').trim();
      }
      await new Promise((resolve) => setTimeout(resolve, 20));
    }
    throw new Error(`no answer to "${a_what}"`);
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
  // (a game that runs is waited for half a minute)
  assert.ok(Date.now() - since < 25000);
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

const modsOf = (v, a_mods) => { v.state.persistent.mods.skyrimse = Object.fromEntries(a_mods.map(([id, rules]) => [id, { id, state: 'installed', installationPath: id, rules }])); };
const wins = (v, a_wins) => v.ask('rules ' + JSON.stringify(Object.entries(a_wins).map(([mod, over]) => ({ mod, over }))));

test('an output wins by rules of its own, sent again with another build', async () => {
  const v = vortex(goesThrough);
  modsOf(v, [['A output'], ['B output'], ['Meshes'], ['Textures'], ['Gone since']]);
  assert.strictEqual(await wins(v, { 'A output': ['Meshes', 'Gone since'], 'B output': ['A output', 'Meshes', 'never heard of'] }), 'ok');
  assert.deepStrictEqual(v.rulesOf('A output'), ['after Gone since', 'after Meshes']);
  assert.deepStrictEqual(v.rulesOf('B output'), ['after A output', 'after Meshes']);
  assert.deepStrictEqual(v.rulesOf('Meshes'), []);
  assert.strictEqual(await wins(v, { 'A output': ['Meshes', 'Textures'], 'B output': [] }), 'ok');
  assert.deepStrictEqual(v.rulesOf('A output'), ['after Meshes', 'after Textures']);
  assert.deepStrictEqual(v.rulesOf('B output'), []);
});

test("the player's rules stay and win, straight or over another mod", async () => {
  const v = vortex(goesThrough);
  const theirs = (type, id) => ({ type, reference: { id } });
  modsOf(v, [['Output'], ['Last word', [theirs('after', 'Output')]], ['After the last word', [theirs('after', 'Last word')]], ['Under it'], ['Told already']]);
  v.state.persistent.mods.skyrimse.Output.rules = [theirs('after', 'Told already')];
  await wins(v, { Output: ['Last word', 'After the last word', 'Under it', 'Told already'] });
  assert.deepStrictEqual(v.rulesOf('Output'), ['after Told already (theirs)', 'after Under it', 'before After the last word']);
  assert.deepStrictEqual(v.order.filter((m) => m !== 'Told already' && m !== 'Under it'), ['Output', 'Last word', 'After the last word']);
});

test("a rule that closes a circle with one of Vortex's own database goes again", async () => {
  const v = vortex(goesThrough);
  modsOf(v, [['Output'], ['Meshes'], ['Textures']]);
  v.hidden = [['Output', 'Meshes']];
  assert.strictEqual(await wins(v, { Output: ['Meshes', 'Textures'] }), 'ok');
  assert.deepStrictEqual(v.rulesOf('Output'), ['after Textures']);
});

test('three thousand rules are in place before the answer', async () => {
  const v = vortex(goesThrough);
  const many = Array.from({ length: 3000 }, (_, i) => 'Mod ' + i);
  modsOf(v, [['Output'], ...many.map((m) => [m])]);
  assert.strictEqual(await wins(v, { Output: many }), 'ok');
  assert.strictEqual(v.rulesOf('Output').length, 3000);
});

test('deployed is said once the plugins are sorted, which Vortex does after it', async () => {
  const v = vortex(async (a_v, callback) => {
    a_v.busy('mods', 'deployment', true);
    await a_v.didDeploy();
    a_v.busy('mods', 'deployment', false);
    callback(null);
    setTimeout(() => a_v.busy('plugins', 'sorting', true), 400);
    setTimeout(() => { sorted = true; a_v.busy('plugins', 'sorting', false); }, 2500);
  });
  let sorted = false;
  v.state.settings.plugins.autoSort = true;
  v.state.loadOrder = { 'a.esp': { name: 'a.esp', enabled: true, loadOrder: 0 } };
  assert.strictEqual(await v.ask('deploy'), 'deployed');
  assert.ok(sorted);
});

test('asked to rest, it answers once the deploy or purge under way is over', async () => {
  const v = vortex(goesThrough);
  assert.strictEqual(await v.ask('rest'), 'ok');
  for (const work of ['deployment', 'purging']) {
    v.busy('mods', work, true);
    const since = Date.now();
    setTimeout(() => v.busy('mods', work, false), 600);
    assert.strictEqual(await v.ask('rest'), 'ok');
    assert.ok(Date.now() - since >= 550, work);
  }
  v.busy('mods', 'deployment', true);
  setTimeout(() => {
    v.active = { id: 'another', name: 'Other' };
    v.busy('mods', 'deployment', false);
  }, 300);
  assert.match(await v.ask('rest'), /switch to it in Vortex$/);
});

test('a question of its own and its progress are told while it works', async () => {
  let done;
  const v = vortex(async (a_v, callback) => { await a_v.didDeploy(); done = () => callback(null); });
  const folder = path.join(v.data, 'tool runner');
  const heard = [];
  const look = setInterval(() => {
    fs.readdirSync(folder).filter((n) => /^wait \w+\.txt$/.test(n)).forEach((n) => {
      const said = fs.readFileSync(path.join(folder, n), 'utf8');
      if (said !== heard[heard.length - 1]) {
        heard.push(said);
      }
    });
  }, 20);
  const answer = v.ask('deploy');
  const at = (text, percent) => { v.state.session.base.progress = { mods: { deployment: { text, percent } } }; };
  const after = (ms) => new Promise((resolve) => { setTimeout(resolve, ms); });
  const says = async (said) => { for (const since = Date.now(); heard[heard.length - 1] !== said && Date.now() - since < SOON;) { await after(20); } };
  at('Deploying', 10);
  await says('works Deploying 10');
  // a box that hinders nothing, then one that does
  v.state.session.notifications = { dialogs: [{ title: 'Some news' }] };
  at('Deploying', 20);
  await says('works Deploying 20');
  // (its next sign, two seconds on, says the same)
  await after(3000);
  v.busy('mods', 'deployment', true);
  await says('asks Some news');
  v.state.session.mods = { changes: [{ filePath: 'a.nif' }] };
  await says('asks External Changes');
  v.state.session.mods = {};
  v.state.session.notifications = {};
  done();
  assert.strictEqual(await answer, 'deployed');
  clearInterval(look);
  assert.deepStrictEqual(heard, ['works Deploying 10', 'works Deploying 20', 'asks Some news', 'asks External Changes']);
  assert.deepStrictEqual(fs.readdirSync(folder).filter((n) => n.startsWith('wait')), []);
});

test('an output whose folder is gone leaves the list, no other mod does', async () => {
  const v = vortex(goesThrough);
  const by = (id, author) => [id, { id, state: 'installed', installationPath: id, attributes: { name: id, author } }];
  v.state.persistent.mods.skyrimse = Object.fromEntries([by('Gone', 'Tool Runner'), by('There', 'Tool Runner'), by('Theirs', 'somebody')]);
  fs.mkdirSync(path.join(v.data, 'There'));
  assert.strictEqual(await v.ask('drop Gone'), 'ok');
  assert.strictEqual(await v.ask('drop There'), 'not taken out');
  assert.strictEqual(await v.ask('drop Theirs'), 'not taken out');
  assert.strictEqual(await v.ask('drop never there'), 'not taken out');
  assert.deepStrictEqual(Object.keys(v.state.persistent.mods.skyrimse), ['There', 'Theirs']);
});

test('a plugin rule of ours stands where LOOT has no word, and goes when it is not wanted', async () => {
  const v = vortex(goesThrough);
  v.state.settings.plugins.autoSort = true;
  v.state.userlist.plugins = [{ name: 'Theirs.esp', after: ['Mine.esp'] }];
  const order = (a_list) => v.ask('order ' + JSON.stringify(a_list.map(([plugin, after]) => ({ plugin, after }))));
  const list = () => v.state.userlist.plugins.filter((p) => p.after.length > 0).map((p) => `${p.name}: ${p.after.join(', ')}`);
  assert.strictEqual(await order([['PG_1.esp', 'Synthesis.esp'], ['Mine.esp', 'Theirs.esp'], ['Theirs.esp', 'Mine.esp']]), 'ok');
  assert.deepStrictEqual(list(), ['Theirs.esp: Mine.esp', 'pg_1.esp: synthesis.esp']);
  assert.strictEqual(await order([['PG_1.esp', 'Synthesis.esp'], ['DynDOLOD.esp', 'Occlusion.esp']]), 'ok');
  assert.deepStrictEqual(list(), ['Theirs.esp: Mine.esp', 'pg_1.esp: synthesis.esp']);
  assert.strictEqual(await order([]), 'ok');
  assert.deepStrictEqual(list(), ['Theirs.esp: Mine.esp']);
  const sorts = v.sortCalls();
  v.state.settings.plugins.autoSort = false;
  await order([['PG_1.esp', 'Synthesis.esp']]);
  assert.strictEqual(v.sortCalls(), sorts);
  assert.deepStrictEqual(list(), ['Theirs.esp: Mine.esp']);
});

test('an answer that cannot be written at once is written a moment later', async () => {
  const v = vortex(goesThrough);
  const folder = path.join(v.data, 'tool runner');
  fs.mkdirSync(path.join(folder, 'done held.txt.part'));
  setTimeout(() => fs.rmdirSync(path.join(folder, 'done held.txt.part')), 2500);
  fs.writeFileSync(path.join(folder, 'ask held.txt'), 'in profile\ndeploy');
  for (const since = Date.now(); !fs.existsSync(path.join(folder, 'done held.txt')) && Date.now() - since < SOON;) {
    await new Promise((resolve) => { setTimeout(resolve, 20); });
  }
  assert.strictEqual(fs.readFileSync(path.join(folder, 'done held.txt'), 'utf8').trim(), 'deployed');
  assert.strictEqual(v.deploys, 1);
});

test('the shared folder taken away while Vortex runs is made again, and keeps no processor busy', async () => {
  const v = vortex(goesThrough);
  const folder = path.join(v.data, 'tool runner');
  await v.ask('deploy');
  const before = process.cpuUsage();
  fs.rmSync(folder, { recursive: true, force: true });
  await new Promise((resolve) => { setTimeout(resolve, 4000); });
  const { user, system } = process.cpuUsage(before);
  assert.ok(user + system < 1500000, `${(user + system) / 1000} ms of processor time in 4 seconds`);
  assert.strictEqual(JSON.parse(fs.readFileSync(path.join(folder, 'state.json'), 'utf8')).profile, 'Test');
  assert.strictEqual(await v.ask('deploy'), 'deployed');
});

// (the extension looks at its folder for as long as Vortex runs)
test.after(() => setTimeout(() => process.exit(process.exitCode ?? 0), 100));

test('a question left by a run that went down is not carried out at the next start', async () => {
  // (a sign of a few seconds ago is of a question that ended with the Vortex before this one)
  const v = vortex(goesThrough, { 'ask old1.txt': ['in profile\ndeploy', 3600], 'done old2.txt': ['ok', 3600], 'ask new1.txt': ['in profile\ndeploy', 5],
    'wait new2.txt': ['asks External Changes', 5] });
  for (const since = Date.now(); !fs.existsSync(path.join(v.data, 'tool runner', 'done new1.txt')) && Date.now() - since < SOON;) {
    await new Promise((resolve) => { setTimeout(resolve, 20); });
  }
  await new Promise((resolve) => { setTimeout(resolve, 1500); });
  assert.strictEqual(v.deploys, 1);
  assert.deepStrictEqual(fs.readdirSync(path.join(v.data, 'tool runner')).filter((n) => /^(ask|done|wait)/.test(n)), ['done new1.txt']);
});

test('two profiles of one name are told apart, and which mods are ours is told', async () => {
  const v = vortex(goesThrough);
  const by = (id, author) => [id, { id, state: 'installed', installationPath: id, attributes: { name: id, author } }];
  v.state.persistent.mods.skyrimse = Object.fromEntries([by('Ours', 'Tool Runner'), by('Theirs', 'somebody')]);
  const told = async () => {
    await v.ask('deploy');
    return JSON.parse(fs.readFileSync(path.join(v.data, 'tool runner', 'state.json'), 'utf8'));
  };
  v.state.persistent.profiles = { profile: { id: 'profile', gameId: 'skyrimse', name: 'Test' }, other: { id: 'other', gameId: 'fallout4', name: 'Test' } };
  const alone = await told();
  assert.deepStrictEqual([alone.profile, alone.profileId], ['Test', 'profile']);
  assert.deepStrictEqual(alone.mods.map((m) => [m.id, m.made]).sort(), [['Ours', true], ['Theirs', false]]);
  // (a second one of the name changes nothing for the first: its lists stay where they are)
  v.state.persistent.profiles.twin = { id: 'twin', gameId: 'skyrimse', name: 'test' };
  const beside = await told();
  assert.deepStrictEqual([beside.profile, beside.profileId], ['Test', 'profile']);
});

test('where a mod was downloaded is told', async () => {
  const v = vortex(goesThrough);
  const by = (id, attributes) => [id, { id, state: 'installed', installationPath: id, attributes }];
  v.state.persistent.mods.skyrimse = Object.fromEntries([by('A', { source: 'nexus', modId: 52897, downloadGame: 'skyrimse' }), by('B', { source: 'nexus', modId: '12', downloadGame: ['skyrim', 'skyrimse'] }),
    by('C', { source: 'nexus', modId: 7 }), by('D', { source: 'user-generated', modId: 7 }), by('E', { source: 'nexus' }), by('F')]);
  await v.ask('check');
  await v.ask('deploy');
  const { mods } = JSON.parse(fs.readFileSync(path.join(v.data, 'tool runner', 'state.json'), 'utf8'));
  assert.deepStrictEqual(mods.map((m) => m.nexus), ['skyrimse/52897', 'skyrim/12', 'skyrimse/7', '', '', '']);
});

test('a question about another profile changes nothing, and neither does one that names none', async () => {
  const v = vortex(goesThrough);
  modsOf(v, [['Meshes']]);
  v.state.persistent.profiles = { profile: { id: 'profile', gameId: 'skyrimse', name: 'Test' }, other: { id: 'other', gameId: 'skyrimse', name: 'Mine' } };
  const elsewhere = 'Vortex has the profile "Test" active, and this run works in "Mine" - switch to it in Vortex';
  for (const question of ['mod 0 Meshes', 'plugin 0 a.esp', 'deploy', 'check']) {
    assert.strictEqual(await v.ask(question, 'other'), elsewhere);
  }
  assert.deepStrictEqual([v.switched, v.deploys], [[], 0]);
  assert.strictEqual(await v.ask('mod 0 Meshes'), 'ok');
  assert.deepStrictEqual(v.switched, [['profile', 'Meshes', false]]);
  const folder = path.join(v.data, 'tool runner');
  fs.writeFileSync(path.join(folder, 'ask bare.txt'), 'mod 1 Meshes');
  for (const since = Date.now(); !fs.existsSync(path.join(folder, 'done bare.txt')) && Date.now() - since < SOON;) {
    await new Promise((resolve) => { setTimeout(resolve, 20); });
  }
  assert.strictEqual(fs.readFileSync(path.join(folder, 'done bare.txt'), 'utf8').trim(), 'unknown question');
  assert.strictEqual(v.switched.length, 1);
});

test('a profile switched while a deploy waits for a game to be over is not deployed', async () => {
  const v = vortex(goesThrough);
  v.running = { 'skyrimse.exe': { pid: 1 } };
  setTimeout(() => { v.active = { id: 'other', name: 'Mine' }; v.running = {}; }, 300);
  assert.match(await v.ask('deploy'), /^Vortex has the profile "Mine" active/);
  assert.strictEqual(v.deploys, 0);
});

test('it answers when it is asked whether it runs', async () => {
  assert.strictEqual(await vortex(goesThrough).ask('check'), 'ok');
});

test('an answer counts though its sign cannot be taken away', async () => {
  const v = vortex(goesThrough);
  const folder = path.join(v.data, 'tool runner');
  // (a folder of that name is not deleted as a file is)
  fs.mkdirSync(path.join(folder, 'wait stuck.txt'));
  fs.writeFileSync(path.join(folder, 'ask stuck.txt'), 'in profile\ndeploy');
  for (const since = Date.now(); !fs.existsSync(path.join(folder, 'done stuck.txt')) && Date.now() - since < SOON;) {
    await new Promise((resolve) => { setTimeout(resolve, 20); });
  }
  assert.strictEqual(fs.readFileSync(path.join(folder, 'done stuck.txt'), 'utf8').trim(), 'deployed');
});

// the state file cannot be written for a_ms: another program holds it
const stateHeld = (v, a_ms) => {
  const part = path.join(v.data, 'tool runner', 'state.json.part');
  fs.mkdirSync(part);
  setTimeout(() => fs.rmdirSync(part), a_ms);
};
const modsTold = (v) => JSON.parse(fs.readFileSync(path.join(v.data, 'tool runner', 'state.json'), 'utf8')).mods.map((m) => m.id);

test('an answer is given once the state it changed is told', async () => {
  const v = vortex(goesThrough);
  await v.ask('check');
  stateHeld(v, 2500);
  modsOf(v, [['Meshes']]);
  await v.ask('mod 1 Meshes');
  assert.deepStrictEqual(modsTold(v), ['Meshes']);
});

test('a state that could not be written for long is written once it can be, with nothing new to tell', async () => {
  const v = vortex(goesThrough);
  await v.ask('check');
  stateHeld(v, 7000);
  modsOf(v, [['Meshes']]);
  await v.ask('mod 1 Meshes');
  for (const since = Date.now(); modsTold(v).length === 0 && Date.now() - since < SOON;) {
    await new Promise((resolve) => { setTimeout(resolve, 50); });
  }
  assert.deepStrictEqual(modsTold(v), ['Meshes']);
});
