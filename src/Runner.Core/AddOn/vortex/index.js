// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
// Tool Runner's extension inside Vortex. Author: izzydoingit. GPL-3.0-or-later.
//
// It keeps "state.json" in the "tool runner" folder of Vortex's data folder: the active game and profile, its mods, its tools and
// where they are, written again whenever one of them changes. And it answers Tool Runner there: "ask <id>.txt" holds one
// question, "done <id>.txt" gets its answer; until then "wait <id>.txt" says every two seconds what Vortex is at: "asks <title>" while a
// question of its own is open, else "works <how far>". The first line of a question, "in <profile id>", names the profile it is about: with
// another one active nothing is done.
//   check                            asked whether it answers at all                    "ok"
//   rest                             asked to answer once no deploy or purge is under way   "ok"
//   mod 1 <id> / mod 0 <id>          a mod switched in the active profile               "ok"
//   plugin 1 <file> / plugin 0 <file>  a plugin switched                                "ok"
//   deploy                           the active profile deployed, its plugins sorted    "deployed" and what it could not place, else the reason
//   add <folder>                     an output mod made for that folder of the staging folder   "added <id>"
//   drop <id>                        an output mod whose folder is gone taken out of Vortex's list   "ok"
//   rules [{"mod":"<id>","over":["<id>", ...]}, ...]   each of these mods wins over those with the same files   "ok"
//   order [{"plugin":"<file>","after":"<file>"}, ...]   these load in that order, the plugins sorted again   "ok"
// Its button among Vortex's own opens the program named in "program.txt" there. Nothing goes on the network.

const fs = require('fs');
const path = require('path');
const { actions, selectors, util } = require('vortex-api');

const GAME = 'skyrimse';
// goes up with every change of the questions: Tool Runner tells by it whether Vortex runs this file or an older one
const SPEAKS = 4;

function folderOf() {
  return path.join(util.getVortexPath('userData'), 'tool runner');
}

function writeWhole(file, text) {
  fs.writeFileSync(file + '.part', text, 'utf8');
  fs.renameSync(file + '.part', file);
}

function pluginsTxt(store) {
  const name = { gog: 'Skyrim Special Edition GOG', epic: 'Skyrim Special Edition EPIC' }[store] || 'Skyrim Special Edition';
  return path.join(util.getVortexPath('localAppData'), name, 'plugins.txt');
}

// where a mod came from on Nexus: the game as Vortex names it and the mod's number there ('' = from elsewhere)
function nexusOf(mod) {
  const { source, modId, downloadGame } = mod.attributes || {};
  return source === 'nexus' && modId ? `${[].concat(downloadGame || GAME)[0]}/${modId}` : '';
}

// what Tool Runner reads (null while Vortex manages no game yet; another game alone is named)
async function stateOf(api) {
  const state = api.getState();
  const profile = selectors.activeProfile(state);
  const active = selectors.activeGameId(state);
  if (active !== GAME || !profile) {
    return active && active !== GAME ? { game: active } : null;
  }
  const found = (state.settings.gameMode.discovered || {})[GAME] || {};
  const mods = (state.persistent.mods || {})[GAME] || {};
  const downloads = Object.values(state.persistent.downloads.files || {});
  // the mods as Vortex deploys them: a later one's file wins (a circle in the rules leaves them unsorted)
  let ids = Object.keys(mods).filter((id) => mods[id].state === 'installed');
  try {
    ids = (await util.sortMods(GAME, ids.map((id) => mods[id]), api)).map((mod) => mod.id);
  } catch (err) {
    // the order they are listed in stays
  }
  return {
    speaks: SPEAKS,
    game: GAME,
    gameDir: found.path || '',
    // (two profiles can have one name)
    profile: profile.name,
    profileId: profile.id,
    staging: selectors.installPathForGame(state, GAME),
    downloads: selectors.downloadPathForGame(state, GAME),
    downloading: downloads.filter((d) => d.state === 'started' || d.state === 'finalizing').length,
    pluginsTxt: pluginsTxt(found.store),
    mods: ids.map((id) => ({
      id,
      folder: mods[id].installationPath || '',
      type: mods[id].type || '',
      name: util.renderModName(mods[id]),
      on: !!util.getSafe(profile, ['modState', id, 'enabled'], false),
      made: (mods[id].attributes || {}).author === OURS,
      nexus: nexusOf(mods[id]),
    })),
    tools: Object.values(found.tools || {}).filter((t) => t && t.path).map((t) => ({
      name: t.name || path.basename(t.path, '.exe'), path: t.path, args: (t.parameters || []).join(' '),
    })),
  };
}

// Vortex deploys nothing while it takes the game or a tool for running - it looks every few seconds, so one just closed still
// counts - and it calls that, as a deploy that failed, done
const ENDED_WAIT = 30000;
let ended = [];
let deployed = 0;

const busyWith = (api, part) => util.getSafe(api.getState(), ['session', 'base', 'activity', part], []);
const sleep = (ms) => new Promise((resolve) => { setTimeout(resolve, ms); });

// an answer is waited for, and no second one is given: a virus scanner that holds the new file for a moment is waited out
async function tell(file, text) {
  for (let tries = 0; ; tries += 1) {
    try {
      writeWhole(file, text);
      return;
    } catch (err) {
      if (tries === 50) {
        throw err;
      }
      await sleep(100);
    }
  }
}

// Vortex calls a deploy done and sorts the plugins after it, once nothing else of its own works on the mods; its plugin list is written
// a moment later still. Whoever reads that list before then reads it while it turns
const SORT_BEGINS = 15000, SORT_WAIT = 300000, LIST_RESTS = 1000;
let sorts = 0;

async function sorted(api, before) {
  // (no order in its state: the profile leaves the plugins alone, and nothing is sorted)
  if (!util.getSafe(api.getState(), ['settings', 'plugins', 'autoSort'], false) || Object.keys(api.getState().loadOrder || {}).length === 0) {
    return;
  }
  const until = Date.now() + SORT_WAIT;
  let begins = Date.now() + SORT_BEGINS;
  while (sorts === before && Date.now() < Math.min(begins, until)) {
    await sleep(50);
    if (busyWith(api, 'mods').length > 0 || busyWith(api, 'plugins').length > 0) {
      begins = Date.now() + SORT_BEGINS;
    }
  }
}

// the plugin list as it stands once nothing writes it any more
async function listRests(api) {
  const found = util.getSafe(api.getState(), ['settings', 'gameMode', 'discovered', GAME], {});
  const file = pluginsTxt(found.store);
  const at = () => {
    try {
      return fs.statSync(file).mtimeMs;
    } catch (err) {
      return 0;
    }
  };
  const until = Date.now() + 10 * LIST_RESTS;
  for (let was = at(), since = Date.now(); Date.now() - since < LIST_RESTS && Date.now() < until;) {
    await sleep(50);
    const now = at();
    if (now !== was) {
      was = now;
      since = Date.now();
    }
  }
}

const running = (api) => Object.keys(util.getSafe(api.getState(), ['session', 'base', 'toolsRunning'], {}));

// the program this extension's button opens ('' before one was named)
function programOf() {
  try {
    return fs.readFileSync(path.join(folderOf(), 'program.txt'), 'utf8').trim();
  } catch (err) {
    return '';
  }
}

// Rules for LOOT where its own list has no word on two plugins of ours. Vortex gives such a rule no room for a mark, so which ones came
// from here is kept in a file; one of the player's, either way round, stays
async function setOrder(api, wanted) {
  const file = path.join(folderOf(), 'plugin rules.json');
  let had = [];
  try {
    had = JSON.parse(fs.readFileSync(file, 'utf8'));
  } catch (err) {
    // (none so far)
  }
  const is = (a, b) => a.toLowerCase() === b.toLowerCase();
  const same = (a, b) => is(a.plugin, b.plugin) && is(a.after, b.after);
  const told = (plugin, after) => util.getSafe(api.getState(), ['userlist', 'plugins'], [])
    .some((p) => is(p.name, plugin) && (p.after || []).some((a) => is(a.name || a, after)));
  const say = async (type, list) => {
    list.forEach((r) => api.store.dispatch({ type, payload: { pluginId: r.plugin.toLowerCase(), reference: r.after.toLowerCase(), type: 'after' } }));
    // (LOOT reads the rules from Vortex's file of them, which is written a moment later)
    await sleep(1000);
    const failed = await new Promise((resolve) => { api.events.emit('autosort-plugins', false, resolve); });
    await listRests(api);
    return failed;
  };
  if (!util.getSafe(api.getState(), ['settings', 'plugins', 'autoSort'], false)) {
    return 'ok';
  }
  const gone = had.filter((h) => !wanted.some((w) => same(h, w)));
  const added = wanted.filter((w) => !told(w.plugin, w.after) && !told(w.after, w.plugin));
  const keep = had.filter((h) => !gone.includes(h) && told(h.plugin, h.after));
  writeWhole(file, JSON.stringify([...keep, ...added]));
  if (gone.length > 0) {
    await say('REMOVE_USERLIST_RULE', gone);
  }
  if (added.length > 0 && await say('ADD_USERLIST_RULE', added)) {
    // (a circle with rules of LOOT's or the player's: theirs count)
    await say('REMOVE_USERLIST_RULE', added);
    writeWhole(file, JSON.stringify(keep));
  }
  return 'ok';
}

// what Vortex is at: a question of its own waits for the player, or how far its work is
// (a box that is open while the work goes on is no question it waits for)
let lastWork = '';

function atNow(api) {
  const session = api.getState().session;
  if (util.getSafe(session, ['mods', 'changes'], []).length > 0) {
    return 'asks External Changes';
  }
  const { text, percent } = util.getSafe(session, ['base', 'progress', 'mods', 'deployment'], {});
  const work = `works ${text || ''} ${percent || 0}`;
  const [box] = util.getSafe(session, ['notifications', 'dialogs'], []);
  const stands = work === lastWork;
  lastWork = work;
  return box && stands && busyWith(api, 'mods').includes('deployment') ? 'asks ' + (box.title || 'a question') : work;
}

// Another profile is active than the one a question is about ('' = the very one): a switch would land in a profile no put-back knows of.
// (Asked again after each wait: the player can switch meanwhile)
function elsewhere(api, meant) {
  const state = api.getState();
  const profile = selectors.activeProfile(state) || { name: '' };
  if (profile.id === meant) {
    return '';
  }
  const own = ((state.persistent.profiles || {})[meant] || {}).name || meant;
  return `Vortex has the profile "${profile.name}" active, and this run works in "${own}" - switch to it in Vortex`;
}

// a deploy or a purge of the player's own is waited out: what it did is on record only at its end
const REST_WAIT = 1800000;

async function rests(api, meant) {
  for (const until = Date.now() + REST_WAIT; busyWith(api, 'mods').some((at) => at === 'deployment' || at === 'purging');) {
    if (Date.now() > until) {
      return 'Vortex still deploys after half an hour - let it finish, then start again';
    }
    await sleep(100);
  }
  return elsewhere(api, meant) || 'ok';
}

async function deploy(api, meant) {
  // (Vortex names a running tool by its file name in small letters; Tool Runner itself never ends while it waits here)
  if (running(api).includes(path.win32.basename(programOf() || 'Tool Runner.exe').toLowerCase())) {
    return 'not deployed: Tool Runner was started from Vortex\'s dashboard, and Vortex deploys nothing while a tool of its dashboard runs - '
      + 'close Tool Runner, open it with its button in Vortex or from its folder, then run again from this step';
  }
  const until = Date.now() + ENDED_WAIT;
  while (running(api).length > 0 && Date.now() < until) {
    await new Promise((resolve) => {
      ended.push(resolve);
      setTimeout(resolve, until - Date.now());
    });
  }
  const left = running(api);
  if (left.length > 0) {
    return `not deployed: Vortex still takes ${left.join(', ')} for running`;
  }
  const other = elsewhere(api, meant);
  if (other) {
    return other;
  }
  const before = deployed;
  const sortsBefore = sorts;
  // (as a deploy pressed by hand: Vortex's own question before an automatic one is not asked)
  const err = await new Promise((resolve) => api.events.emit('deploy-mods', resolve, undefined, undefined, { manual: true, failOnError: true }));
  if (err) {
    return 'not deployed: ' + (err.message || String(err));
  }
  if (deployed === before) {
    return 'not deployed: Vortex did not finish it, its notice says why';
  }
  await sorted(api, sortsBefore);
  await listRests(api);
  // (files it could not place one by one stop no deploy: Vortex keeps them on a list, an earlier one has no such list)
  const missed = util.getSafe(api.getState(), ['session', 'mods', 'deploymentFailures', GAME], []);
  const from = [...new Set(missed.map((f) => f.source).filter((s) => s))];
  return missed.length === 0 ? 'deployed' : `deployed but for ${missed.length} file(s) of ${from.slice(0, 3).join(', ')}${from.length > 3 ? ', ...' : ''}`;
}

// Which of two mods with the same file wins is a rule in Vortex, and without one it refuses to start the game. These stand on the output
// mods alone and carry this mark; the player's own stay, and win over them
const OURS = 'Tool Runner';

// a question still in the folder when Vortex starts is asked by a run that waits for Vortex to come back only this long after it was put
const OLD_QUESTION = 60000;

async function setRules(api, wanted) {
  const mods = (api.getState().persistent.mods || {})[GAME] || {};
  const known = Object.keys(mods);
  const ours = (rule) => rule.comment === OURS;
  // what stands before what: by the player's rules, then by these too
  const before = new Map(known.map((id) => [id, new Set()]));
  for (const id of known) {
    for (const rule of (mods[id].rules || []).filter((r) => !ours(r) && !r.ignored && ['before', 'after'].includes(r.type))) {
      const other = util.findModByRef(rule.reference, mods);
      if (other && other.id !== id && before.has(other.id)) {
        before.get(rule.type === 'after' ? id : other.id).add(rule.type === 'after' ? other.id : id);
      }
    }
  }
  const comesAfter = (id, other) => {
    const seen = new Set([id]);
    for (const at of seen) {
      if (before.get(at).has(other)) {
        return true;
      }
      before.get(at).forEach((next) => seen.add(next));
    }
    return false;
  };
  let rules = [];
  for (const { mod, over } of wanted.filter((w) => before.has(w.mod))) {
    for (const id of over.filter((o) => o !== mod && before.has(o))) {
      if (before.get(mod).has(id) || before.get(id).has(mod)) {
        continue;
      }
      const type = comesAfter(id, mod) ? 'before' : 'after';
      before.get(type === 'after' ? mod : id).add(type === 'after' ? id : mod);
      rules.push({ mod, rule: { type, reference: { id, idHint: id }, comment: OURS } });
    }
  }
  const put = () => {
    const batch = [];
    const same = (a, b) => a.type === b.type && a.reference.id === b.reference.id;
    for (const { mod } of wanted.filter((w) => before.has(w.mod))) {
      const has = (api.getState().persistent.mods[GAME][mod].rules || []).filter(ours);
      const wants = rules.filter((r) => r.mod === mod).map((r) => r.rule);
      has.filter((h) => !wants.some((w) => same(h, w))).forEach((rule) => batch.push(actions.removeModRule(GAME, mod, rule)));
      wants.filter((w) => !has.some((h) => same(h, w))).forEach((rule) => batch.push(actions.addModRule(GAME, mod, rule)));
    }
    // (sent in parts Vortex takes at once: a longer list it sends on later, and the deploy after this would not see all of it)
    while (batch.length > 0) {
      util.batchDispatch(api.store, batch.splice(0, 200));
    }
  };
  put();
  // (rules of Vortex's own mod database count for its order too: those of ours that close a circle with one go again)
  try {
    const now = api.getState().persistent.mods[GAME];
    const on = selectors.activeProfile(api.getState()).modState || {};
    await util.sortMods(GAME, Object.keys(now).filter((id) => (on[id] || {}).enabled).map((id) => now[id]), api);
  } catch (err) {
    const circles = err.cycles || [];
    const kept = rules.filter((r) => !circles.some((c) => c.includes(r.mod) && c.includes(r.rule.reference.id)));
    if (kept.length < rules.length) {
      rules = kept;
      put();
    }
  }
  return 'ok';
}

async function answer(api, question) {
  const state = api.getState();
  const profile = selectors.activeProfile(state);
  if (selectors.activeGameId(state) !== GAME || !profile) {
    return 'Vortex does not manage Skyrim Special Edition right now';
  }
  const [, meant, asked] = /^in ([^\r\n]*)\r?\n([^]*)$/.exec(question) || [];
  if (asked === undefined) {
    return 'unknown question';
  }
  const other = elsewhere(api, meant);
  if (other) {
    return other;
  }
  const [what, ...rest] = asked.trim().split(' ');
  if (what === 'check') {
    return 'ok';
  }
  if (what === 'rest') {
    return rests(api, meant);
  }
  if (what === 'deploy') {
    return deploy(api, meant);
  }
  if (what === 'rules') {
    return setRules(api, JSON.parse(rest.join(' ')));
  }
  if (what === 'order') {
    return setOrder(api, JSON.parse(rest.join(' ')));
  }
  if (what === 'add') {
    const name = rest.join(' ');
    const mods = (state.persistent.mods || {})[GAME] || {};
    const there = Object.keys(mods).find((id) => (mods[id].installationPath || '').toLowerCase() === name.toLowerCase());
    if (there) {
      return 'added ' + there;
    }
    fs.mkdirSync(path.join(selectors.installPathForGame(state, GAME), name), { recursive: true });
    await util.toPromise((cb) => api.events.emit('create-mod', GAME, {
      id: name, state: 'installed', type: '', installationPath: name,
      attributes: { name, author: 'Tool Runner', installTime: new Date().toISOString() },
    }, cb));
    return 'added ' + name;
  }
  const on = rest[0] === '1';
  const id = rest.slice(1).join(' ');
  if (what === 'drop') {
    // (left there, Vortex asks at its next start about mods that were "changed on disk". Never a mod of the player's, never one that is there)
    const gone = rest.join(' ');
    const mod = ((state.persistent.mods || {})[GAME] || {})[gone];
    if (!mod || (mod.attributes || {}).author !== OURS || fs.existsSync(path.join(selectors.installPathForGame(state, GAME), mod.installationPath))) {
      return 'not taken out';
    }
    Object.keys(state.persistent.profiles || {}).filter((p) => util.getSafe(state, ['persistent', 'profiles', p, 'modState', gone], undefined) !== undefined)
      .forEach((p) => api.store.dispatch(actions.forgetMod(p, gone)));
    api.store.dispatch(actions.removeMod(GAME, gone));
    return 'ok';
  }
  if (what === 'mod' && id) {
    if (!((state.persistent.mods || {})[GAME] || {})[id]) {
      return 'Vortex has no such mod any more';
    }
    api.store.dispatch(actions.setModEnabled(profile.id, id, on));
    return 'ok';
  }
  if (what === 'plugin' && id) {
    // (an action of Vortex's own plugin extension, which gives other extensions no function for it)
    api.store.dispatch({ type: 'SET_PLUGIN_ENABLED', payload: { pluginName: id, enabled: on } });
    return 'ok';
  }
  return 'unknown question';
}

function openProgram(api) {
  const program = programOf();
  try {
    fs.accessSync(program);
  } catch (err) {
    api.sendNotification({ type: 'warning', id: 'tool-runner-gone', message: 'Tool Runner is no longer where it was - press Add to Vortex in its New setup again' });
    return;
  }
  api.runExecutable(program, [], { cwd: path.dirname(program), detach: true, suggestDeploy: false })
    .catch((err) => api.sendNotification({ type: 'warning', id: 'tool-runner-start', message: 'Tool Runner did not start: ' + err.message }));
}

function init(context) {
  context.registerAction('global-icons', 90, 'launch-simple', {}, 'Tool Runner', () => openProgram(context.api), () => selectors.activeGameId(context.api.getState()) === GAME);
  context.once(() => {
    const api = context.api;
    const folder = folderOf();
    fs.mkdirSync(folder, { recursive: true });
    let last = '';
    // (what could not be written is owed: nothing may change in Vortex for hours, and a run would read the old state as the player's)
    let owed = false;
    const keepNow = async () => {
      try {
        const now = await stateOf(api);
        const text = now === null ? '' : JSON.stringify(now, null, 1);
        const file = path.join(folder, 'state.json');
        if (text !== '' && (text !== last || !fs.existsSync(file))) {
          owed = true;
          fs.mkdirSync(folder, { recursive: true });
          await tell(file, text);
          last = text;
        }
        owed = false;
      } catch (err) {
        api.sendNotification({ type: 'warning', id: 'tool-runner-state', message: 'Tool Runner could not be told of the mod list: ' + err.message });
      }
    };
    // (one after another: a slow older look never writes over a newer one)
    let going = Promise.resolve();
    const keep = () => {
      going = going.then(keepNow);
      return going;
    };
    const soon = new util.Debouncer(keep, 300);
    for (const at of [['persistent', 'profiles'], ['persistent', 'mods', GAME], ['settings', 'profiles'], ['settings', 'gameMode', 'discovered', GAME],
      ['persistent', 'downloads', 'files']]) {
      api.onStateChange(at, () => soon.schedule());
    }
    api.events.on('gamemode-activated', () => soon.schedule());
    // (Vortex says this only of a deploy that went through)
    api.onAsync('did-deploy', async () => { deployed += 1; });
    api.onStateChange(['session', 'base', 'toolsRunning'], () => {
      const waiting = ended;
      ended = [];
      waiting.forEach((resolve) => resolve());
    });
    // (a sort says that it begins and ends among what Vortex is busy with; one that failed ends as well, and tells the player itself)
    api.onStateChange(['session', 'base', 'activity'], (was, now) => {
      const sorting = (at) => util.getSafe(at, ['plugins'], []).includes('sorting');
      if (sorting(was) && !sorting(now)) {
        sorts += 1;
      }
    });
    keep().catch(() => undefined);

    // what a run left that went down together with Vortex: nobody waits for it, and carried out now it would switch the player's mods
    // (a "wait" is written here alone: one that stands now speaks of a question that ended with the Vortex before this one)
    for (const n of fs.readdirSync(folder).filter((f) => /^(ask|done|wait) \w+\.txt$/.test(f))) {
      try {
        if (n.startsWith('wait ') || Date.now() - fs.statSync(path.join(folder, n)).mtimeMs > OLD_QUESTION) {
          fs.unlinkSync(path.join(folder, n));
        }
      } catch (err) {
        // (gone meanwhile)
      }
    }

    const busy = new Set();
    const look = async () => {
      const asks = fs.readdirSync(folder).filter((n) => /^ask \w+\.txt$/.test(n) && !busy.has(n));
      for (const n of asks) {
        busy.add(n);
        try {
          const question = fs.readFileSync(path.join(folder, n), 'utf8');
          fs.unlinkSync(path.join(folder, n));
          const waits = path.join(folder, n.replace(/^ask /, 'wait '));
          const life = setInterval(() => {
            try {
              writeWhole(waits, atNow(api));
            } catch (err) {
              // (held for a moment: the next one tells)
            }
          }, 2000);
          let said;
          try {
            said = await answer(api, question);
          } catch (err) {
            said = 'failed: ' + err.message;
          } finally {
            clearInterval(life);
            try {
              fs.rmSync(waits, { force: true });
            } catch (err) {
              // (held by another program for a moment: Tool Runner takes it away too, and the answer counts)
            }
          }
          // (the lists first: whoever hears the answer reads them next)
          await keep();
          await tell(path.join(folder, n.replace(/^ask /, 'done ')), said + '\n');
        } catch (err) {
          // the question went back, or is still being written: the next notice of the folder finds it
        } finally {
          busy.delete(n);
        }
      }
    };
    // (of a folder that was taken away the watch tells without end, by the folder's own whole name, and keeps a processor busy with it: it
    // is given up then, and the folder and its watch are made again)
    let watch = null;
    const heed = () => {
      fs.mkdirSync(folder, { recursive: true });
      const own = fs.watch(folder, (what, name) => {
        if (!path.isAbsolute(name || '') && fs.existsSync(folder)) {
          look().catch(() => undefined);
        } else if (watch === own) {
          own.close();
          watch = null;
        }
      });
      own.on('error', () => { watch = null; });
      watch = own;
    };
    heed();
    // (Windows can lose a notice)
    setInterval(() => {
      if (watch === null) {
        try {
          heed();
          keep().catch(() => undefined);
        } catch (err) {
          // (not to be made this moment: tried again)
        }
      } else if (owed) {
        owed = false;
        keep().catch(() => undefined);
      }
      look().catch(() => undefined);
    }, 2000);
    look().catch(() => undefined);
  });
  return true;
}

module.exports = { default: init };
