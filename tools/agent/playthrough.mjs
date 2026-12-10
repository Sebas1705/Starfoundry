// Playability verification driver: drives the REAL game client through godot-mcp-runtime (attach mode), one phase per run.
// Usage: node playthrough.mjs <mcpEntry.js> <godotConsoleExe> <playCopyGameDir> <outDir> <phase> [gameArgs...]
// Phases are listed at the bottom. Never point it at the real checkout (attach mode edits project.godot).
// Game args after the phase go after `--agent`, e.g. `--scenario=06_salvage_run` (skips the menu).
import { spawn } from 'node:child_process';
import { createInterface } from 'node:readline';
import { copyFileSync, existsSync, mkdirSync, openSync, readFileSync, unlinkSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

const [entry, godot, project, outDir, phase, ...gameArgs] = process.argv.slice(2);
if (!entry || !godot || !project || !outDir || !phase) { console.error('usage: node playthrough.mjs <entry.js> <godot.exe> <game dir> <outDir> <phase> [gameArgs]'); process.exit(2); }
mkdirSync(outDir, { recursive: true });

const srv = spawn('node', [entry], { windowsHide: true, env: { ...process.env, GODOT_PATH: godot, GODOT_MCP_DISABLE_ELICITATION: 'true' }, stdio: ['pipe', 'pipe', 'inherit'] });
const waiting = new Map(); let nextId = 1;
createInterface({ input: srv.stdout }).on('line', l => { try { const m = JSON.parse(l); waiting.get(m.id)?.(m); } catch { /* not a response */ } });
const rpc = (method, params) => { const id = nextId++; const p = new Promise(r => waiting.set(id, r)); srv.stdin.write(JSON.stringify({ jsonrpc: '2.0', id, method, params }) + '\n'); return p; };
async function tool(name, args = {}) {
  const m = await rpc('tools/call', { name, arguments: args });
  if (m.error) throw new Error(`${name}: ${JSON.stringify(m.error)}`);
  const txt = (m.result.content || []).map(c => c.text ?? '').join('');
  let data; try { data = JSON.parse(txt); } catch { data = txt; }
  if (m.result.isError) throw new Error(`${name}: ${txt.slice(0, 300)}`);
  return data;
}
const sleep = ms => new Promise(r => setTimeout(r, ms));
const input = (...actions) => tool('simulate_input', { actions });
const log = (...a) => console.log(...a);
const T0 = Date.now();
const secs = () => ((Date.now() - T0) / 1000).toFixed(1);

// ---- helpers ------------------------------------------------------------------------------------------------
const key = (k, hold_ms) => input(hold_ms ? { type: 'key', key: k, hold_ms } : { type: 'key', key: k });
const keyDown = k => input({ type: 'key', key: k, pressed: true });
const keyUp = k => input({ type: 'key', key: k, pressed: false });
const click = name => input({ type: 'click_element', element: name });
const ui = async () => (await tool('get_ui_elements', {})).elements ?? [];
const names = async re => (await ui()).map(e => e.name ?? '').filter(n => re.test(n));
const script = async body => {
  const r = await tool('run_script', { script: 'extends RefCounted\nfunc execute(scene_tree: SceneTree) -> Variant:\n' + body.split('\n').map(l => '\t' + l).join('\n') + '\n' });
  return r;
};
// Visible label / button texts (what a human can read), filtered by regex source.
const texts = async (re = '.') => {
  const r = await script(`var out := []\nvar rx := RegEx.create_from_string("${re.replace(/\\/g, '\\\\').replace(/"/g, '\\"')}")\nfor n in scene_tree.root.find_children("*", "", true, false):\n\tif n is Control and n.is_visible_in_tree():\n\t\tvar t := ""\n\t\tif n is Label or n is Button or n is RichTextLabel: t = n.text\n\t\tif t != "" and rx.search(t): out.append(t.replace("\\n", " / "))\nreturn out`);
  return Array.isArray(r) ? r : (r?.result ?? r);
};
const shot = async n => { const r = await tool('take_screenshot', { responseMode: 'path_only' }); const p = r.path ?? r.screenshotPath ?? JSON.stringify(r).slice(0, 200); log(`shot ${n}: ${p}`); return p; };
const logTail = (re, n = 5) => readFileSync(join(outDir, 'game.log'), 'utf8').split(/\r?\n/).filter(l => re.test(l)).slice(-n);
const errors = () => logTail(/ERROR|SCRIPT ERROR|Unhandled exception/i, 20);
const check = (id, pass, evidence) => { log(`CHECK ${id}: ${pass ? 'PASS' : 'FAIL'} | ${evidence}`); return pass; };


// ---- in-engine input and state --------------------------------------------------------------------------------
const FIND = `var play = null\nfor n in scene_tree.root.find_children("*", "Node3D", true, false):\n\tif n.has_method("AgentState"):\n\t\tplay = n\n\t\tbreak\n`;
const unwrap = r => (r && typeof r === 'object' && 'result' in r) ? r.result : r;
const state = async () => { const r = unwrap(await script(FIND + 'return play.call("AgentState") if play else ""')); try { return JSON.parse(r); } catch { return { player: false, raw: String(r).slice(0, 200) }; } };
const mouseMove = (dx, dy) => script(`var e := InputEventMouseMotion.new()\ne.relative = Vector2(${dx}, ${dy})\ne.position = Vector2(640, 360)\nInput.parse_input_event(e)\nreturn 1`);
const mouseButton = (down, button = 1) => script(`var e := InputEventMouseButton.new()\ne.button_index = ${button}\ne.pressed = ${down}\ne.position = Vector2(640, 360)\nInput.parse_input_event(e)\nreturn 1`);
const holdFire = async ms => { await mouseButton(true); await sleep(ms); await mouseButton(false); };
// Closed-loop aim: turns the ship until the crosshair (camera forward) is within tolDeg of the deposit; the mouse is 0.0025 rad per pixel.
async function aimAt(depositId, tolDeg = 2) {
  let err = 999;
  for (let i = 0; i < 6 && err > tolDeg; i++) { const r = unwrap(await script(FIND + `return play.call("AgentFace", ${depositId})`)); err = Number(r); await sleep(150); }
  const s = await state(); const d = s.deposits.find(x => x.id === depositId);
  return { ok: err <= tolDeg || (d && Math.hypot(Math.atan2(d.cx, -d.cz), Math.atan2(d.cy, -d.cz)) < 0.04), errDeg: err, hover: s.hover };
}

// Mouse-aim runs set ship inertia off in the copy's own settings.cfg (the harness turns with a closed loop; the default light inertia
// makes that loop oscillate). The setting is a normal player option.
function presetSettings(inertia) {
  const m = readFileSync(join(project, 'project.godot'), 'utf8').match(/custom_user_dir_name="Godot\/app_userdata\/([^"]+)"/);
  if (!m) return;
  const dir = join(process.env.APPDATA, 'Godot', 'app_userdata', m[1]); mkdirSync(dir, { recursive: true });
  writeFileSync(join(dir, 'settings.cfg'), `[settings]
ship_inertia="${inertia}"
`);
}
async function startGame(extra = []) {
  if (process.env.SF_INERTIA) presetSettings(process.env.SF_INERTIA);
  await rpc('initialize', { protocolVersion: '2024-11-05', capabilities: {}, clientInfo: { name: 'sf-playthrough', version: '1' } });
  srv.stdin.write(JSON.stringify({ jsonrpc: '2.0', method: 'notifications/initialized' }) + '\n');
  const att = tool('run_project', { projectPath: project, attach: true });
  await sleep(500);
  const logFd = openSync(join(outDir, 'game.log'), 'w');
  // SF_WINDOWED=1 opens ONE short window on the primary monitor (position 100,100; SF_RES=WxH, default 1280x720) for screenshots. The owner's rule: one window
  // at a time, guarded by the lock file %TEMP%\sf-window.lock (wait up to 3 minutes for it), and closed as soon as the phase ends.
  const windowed = process.env.SF_WINDOWED === '1';
  if (windowed) await takeWindowLock();
  const lang = process.env.SF_LANG ?? 'en';
  const head = windowed ? ['--windowed', '--position', '100,100', '--resolution', process.env.SF_RES ?? '1280x720'] : ['--headless'];
  game = spawn(windowed ? godot.replace('_console', '') : godot, [...head, '--path', project, '--', '--agent', `--ui-lang=${lang}`, ...extra, ...gameArgs], { windowsHide: !windowed, stdio: ['ignore', logFd, logFd] }); // the GUI exe in a window: the console exe would add a console window
  await att;
  await sleep(2500);
  log('WINDOWS:', winCheck());
}
async function newCampaign(seed = '42') {
  const els = await ui();
  const ng = els.find(e => /^(new game|nueva partida)$/i.test(e.text ?? ''));
  if (!ng) throw new Error('New game button not found');
  await click(ng.name ?? ng.path); await sleep(500);
  await click('TabCampaign'); await input({ type: 'click_element', element: 'SeedField' }, { type: 'text', text: seed });
  await click('StartButton'); await sleep(6000);
}
let game;
const lockPath = join(process.env.TEMP ?? '.', 'sf-window.lock');
let haveLock = false;
async function takeWindowLock() {
  for (let i = 0; i < 90 && existsSync(lockPath); i++) await sleep(2000);
  if (existsSync(lockPath)) throw new Error('sf-window.lock is still held after 3 minutes');
  writeFileSync(lockPath, `sf-playthrough ${process.pid} ${new Date().toISOString()}`); haveLock = true;
}
function releaseWindowLock() { if (haveLock) { try { unlinkSync(lockPath); } catch { /* already gone */ } haveLock = false; } }
// Every Godot / node process we own must have no window (MainWindowHandle = 0).
import { execFileSync } from 'node:child_process';
const winCheck = () => { try { return String(execFileSync('powershell', ['-NoProfile', '-Command', "Get-Process | Where-Object { $_.ProcessName -like 'Godot*' } | ForEach-Object { $_.ProcessName + ':MainWindowHandle=' + $_.MainWindowHandle }"], { windowsHide: true })).trim().split(String.fromCharCode(10)).join(' ; '); } catch (e) { return 'check failed ' + e.message; } };

// ---- phases -------------------------------------------------------------------------------------------------
const phases = {
  async menus() {
    await startGame();
    const byText = async re => (await ui()).find(e => re.test(e.text ?? ''));
    const open = async re => { const b = await byText(re); if (!b) throw new Error('no button ' + re); await click(b.name ?? b.path); await sleep(600); };
    await open(/^credits$/i); const cr = await texts('.');
    check('1.credits-open', cr.length > 4, `${cr.length} texts: ${cr.slice(0, 3).join(' | ').slice(0, 120)}`);
    await key('Escape'); await sleep(500);
    check('1.credits-close', !!(await byText(/^new game$/i)), 'main menu buttons visible again');
    await open(/^controls$/i); const kp = await texts('.');
    check('1.keys-open', kp.some(t => /rebind|reset/i.test(t)), kp.slice(0, 6).join(' | ').slice(0, 160));
    await key('Escape'); await sleep(500);
    check('1.keys-close', !!(await byText(/^new game$/i)), 'main menu again');
    await open(/^new game$/i);
    log('newgame texts:', JSON.stringify(await texts('.')).slice(0, 900));
    log('newgame handles:', (await ui()).map(e => e.name).filter(n => n && !n.startsWith('@')).join(', '));
    await click('TabStory'); await sleep(400);
    log('story texts:', JSON.stringify(await texts('.')).slice(0, 900));
    log('story handles:', (await ui()).map(e => e.name).join(', ').slice(0, 600));
    log('errors:', JSON.stringify(errors()));
  },

  async campaign() {
    await startGame();
    await newCampaign();
    let s = await state();
    check('2.starts-seated', s.player && s.seated === true, `seated=${s.seated} tick=${s.tick} scenario=${s.scenario} mouseLook=${s.mouseLook} hold=${JSON.stringify(s.hold)}`);
    // fly: W held, speed sampled while held (key down, wait, read, key up) so the ramp is visible
    const p0 = s.pos; const series = [];
    await keyDown('W'); for (let i = 0; i < 6; i++) { await sleep(800); series.push(+(await state()).speedCps.toFixed(2)); }
    await keyDown('Shift'); for (let i = 0; i < 3; i++) { await sleep(800); series.push(+(await state()).speedCps.toFixed(2)); }
    await keyUp('Shift'); await keyUp('W');
    const s2 = await state(); const moved = Math.hypot(...s2.pos.map((v, i) => v - p0[i]));
    const progressive = series[0] < series[5] && series[5] > 0;
    check('2.fly-W-Shift-progressive', moved > 0 && progressive, `cells/s every 0.8 s while W held (6 samples) then +Shift (3): ${series}; moved=${moved.toFixed(0)} raw units`);
    await key('Q', 800); await key('E', 800); await key('Space', 800); await key('C', 800);
    const s3 = await state(); check('2.roll-updown-no-crash', s3.player && errors().length === 0, `tick=${s3.tick} errors=${errors().length}`);
    await keyDown('S'); await sleep(2500); await keyUp('S');
    // scan
    const before = (await state()).deposits.length; await key('K'); await sleep(2500); s = await state();
    check('2.scan-K', s.deposits.length >= before, `revealed deposits before=${before} after=${s.deposits.length}: ${s.deposits.slice(0, 6).map(d => `${d.item}#${d.id}@${d.dist.toFixed(0)}`).join(' ')}`);
    // select and mine iron: fly to the nearest iron deposit, aim the crosshair at it, hold fire with the laser slot (key 1)
    const iron = s.deposits.filter(d => d.item === 'core:iron_ore').sort((x, y) => x.dist - y.dist)[0];
    await key('1'); await sleep(300); s = await state();
    log('slot after key 1:', s.arsenalSelected, 'target', JSON.stringify(iron));
    let inRange = false; const trace = [];
    for (let i = 0; i < 40 && !inRange; i++) {
      const ai = await aimAt(iron.id, 3); s = await state(); const d = s.deposits.find(x => x.id === iron.id);
      trace.push(`${d.dist.toFixed(0)}${d.inRange ? 'R' : ''}${ai.ok ? '' : '?'}`);
      if (d.inRange) { inRange = true; break; }
      await keyDown('W'); await sleep(d.dist > 40 ? 2500 : 900); await keyUp('W'); await sleep(300);
    }
    log('approach trace (dist, R = in range):', trace.join(' '));
    await keyDown('S'); await sleep(1500); await keyUp('S'); // brake
    for (let i = 0; i < 40; i++) { s = await state(); if (s.deposits.find(x => x.id === iron.id)?.inRange) break; await aimAt(iron.id, 1); await keyDown('W'); await sleep(350); await keyUp('W'); await sleep(500); }
    const aimed = await aimAt(iron.id, 1.5); s = await state();
    check('2.iron-selected', s.hover.kind === 'Deposit' && s.hover.id === iron.id, `aim=${JSON.stringify(aimed)} hover=${JSON.stringify(s.hover)} inRange=${s.deposits.find(x => x.id === iron.id)?.inRange}`);
    const hold0 = s.hold['core:iron_ore'] ?? 0;
    await mouseButton(true); await sleep(3000); const mid = await state(); await sleep(5000); const mid2 = await state(); await mouseButton(false); await sleep(500); s = await state();
    check('2.laser-mines', (s.hold['core:iron_ore'] ?? 0) > hold0, `iron ore hold ${hold0} -> ${mid.hold['core:iron_ore'] ?? 0} (3 s) -> ${mid2.hold['core:iron_ore'] ?? 0} (8 s) -> ${s.hold['core:iron_ore'] ?? 0} after release; laserFiring while held=${mid.laserFiring} miningDeposit=${mid.miningDeposit}`);
    log('hold after mining:', JSON.stringify((await state()).hold));
    // arsenal: V steps, 1-4 pick; fire with nothing to shoot at
    const picks = []; for (const k of ['2', '3', '4', 'V', '1']) { await key(k); await sleep(250); picks.push(`${k}->${(await state()).arsenalSelected}`); }
    await key('2'); await sleep(200); const g0 = logTail(/./, 4000).length; await mouseButton(true); await sleep(2000); const gs = await state(); await mouseButton(false);
    const gl = logTail(/proj|impact|shot|fire|laser|bolt/i, 8);
    log('weapons: ', picks.join(' '), '| armed while firing slot 2:', gs.armed, '| log lines mentioning fire:', JSON.stringify(gl));
    check('2.weapon-switch', new Set(picks.map(p => p.split('->')[1])).size > 1, picks.join(' ') + ` armed=${gs.armed}`);
    await key('1'); await sleep(200);
    // workbench
    // ship computer
    log('hold after weapons:', JSON.stringify((await state()).hold));
    await key('Tab'); await sleep(800); s = await state();
    const tabs = await names(/^Tab(Map|Research|Inventory|Build|Info|Designer|Systems|Settings|Stats)$/);
    check('3.computer-open', s.computerOpen === true, `computerOpen=${s.computerOpen} tabs=${tabs.join(',')}`);
    for (const t of ['Map', 'Research', 'Inventory', 'Build', 'Info', 'Systems', 'Settings', 'Stats']) {
      await click('Tab' + t).catch(() => {}); await sleep(500); const tx = await texts('.');
      check('3.tab-' + t, tx.length > 5, `${tx.length} visible texts, e.g. ${tx.slice(2, 5).join(' | ').slice(0, 110)}`);
    }
    log('Designer tab present:', tabs.includes('TabDesigner'), '(designer is docked-only)');
    await key('Tab'); await sleep(500); s = await state(); check('3.tab-closes', s.computerOpen === false, `computerOpen=${s.computerOpen}`);
    for (const [k, nm] of [['B', 'Build'], ['I', 'Inventory'], ['M', 'Map']]) {
      await key(k); await sleep(600); const st = await state(); const open = st.computerOpen || st.inventoryOpen;
      check('3.key-' + k, open, `computerOpen=${st.computerOpen} inventoryOpen=${st.inventoryOpen} (expected ${nm})`);
      await key('Escape'); await sleep(500);
    }
    s = await state(); log('after Esc closes: computerOpen', s.computerOpen, 'pauseOpen', s.pauseOpen);
    // save, change, load
    s = await state(); const saved = { tick: s.tick, hold: s.hold['core:iron_ore'] ?? 0, pos: s.pos };
    await key('F5'); await sleep(1500);
    const iron2 = (await state()).deposits.find(d => d.id === iron.id); await aimAt(iron.id, 1.5); await mouseButton(true); await sleep(3500); await mouseButton(false); await sleep(300);
    const changed = await state(); log('saved', JSON.stringify(saved), 'changed', JSON.stringify({ tick: changed.tick, hold: changed.hold['core:iron_ore'], pos: changed.pos }));
    await key('F9'); await sleep(3500); const loaded = await state();
    check('4.save-load', loaded.tick <= saved.tick + 120 && (loaded.hold['core:iron_ore'] ?? 0) === saved.hold && Math.hypot(...loaded.pos.map((v, i) => v - saved.pos[i])) < 500, `saved tick=${saved.tick} hold=${saved.hold}; before F9 tick=${changed.tick} hold=${changed.hold['core:iron_ore']}; loaded tick=${loaded.tick} hold=${loaded.hold['core:iron_ore'] ?? 0} posDelta=${Math.hypot(...loaded.pos.map((v, i) => v - saved.pos[i])).toFixed(0)}`);
    globalThis.__s = s;
    await keyDown('Alt'); await sleep(300); s = await state(); log('seated, Alt (look) held: seated', s.seated, 'bench', JSON.stringify(s.bench));
    for (let i = 0; i < 4; i++) { await script(FIND + 'return play.call("AgentFaceBench")'); await sleep(250); }
    s = await state(); log('bench after facing: aimed', s.bench?.aimed, 'dist', s.bench?.dist);
    if (!s.bench?.aimed) { for (let i = 0; i < 6; i++) { await script(FIND + 'return play.call("AgentFaceBench")'); await sleep(250); } s = await state(); log('bench after more facing: aimed', s.bench?.aimed); }
    const ing0 = s.hold['core:iron_ingot'] ?? 0, plate0 = s.hold['core:iron_plate'] ?? 0;
    // ADR 0039: F opens the workbench panel; a craft (8 s) is queued with the row's "+1" button (row 0 smelts, row 1 presses).
    const mouseEvent = (type, x, y, pressed) => script(`var e := InputEvent${type}.new()
e.position = Vector2(${x}, ${y})
e.global_position = e.position
${pressed === undefined ? '' : `e.button_index = 1
e.pressed = ${pressed}`}
scene_tree.root.push_input(e, true)
return 1`);
    const queueOne = async row => {
      const at = String(unwrap(await script(`var p = scene_tree.root.find_child("BenchPanel", true, false)
if p == null or not p.is_visible_in_tree(): return "panel closed"
var bs := []
for n in p.find_children("*", "Button", true, false):
	if n.text == "+1": bs.append(n)
var c: Vector2 = bs[${row}].get_global_rect().get_center()
return "%d,%d" % [int(c.x), int(c.y)]`)));
      const [x, y] = at.split(',').map(Number); if (Number.isNaN(y)) return at;
      await mouseEvent('MouseMotion', x, y); await sleep(150); await mouseEvent('MouseButton', x, y, true); await sleep(100); await mouseEvent('MouseButton', x, y, false);
      return `clicked ${at}`;
    };
    await key('F'); await sleep(800);
    log('queue smelt x2:', await queueOne(0), await sleep(150), await queueOne(0)); await sleep(17500); s = await state(); const ing1 = s.hold['core:iron_ingot'] ?? 0;
    check('2.workbench-smelts', ing1 > ing0, `recipe=${s.bench?.recipe}; ingots ${ing0} -> ${ing1}; ore -> ${s.hold['core:iron_ore'] ?? 0}`);
    log('queue press:', await queueOne(1)); await sleep(9500); s = await state();
    check('2.workbench-crafts-plate', (s.hold['core:iron_plate'] ?? 0) > plate0, `recipe=${s.bench?.recipe}; plates ${plate0} -> ${s.hold['core:iron_plate'] ?? 0}; ingots ${ing1} -> ${s.hold['core:iron_ingot'] ?? 0}`);
    await key('F'); await sleep(500); await keyUp('Alt');
    for (let i = 0; i < 20 && (await state()).bench?.aimed; i++) await sleep(250); // the head swings back to the nose before the next F
    await sleep(1000); await key('F'); await sleep(300);
    // inventory: the slot menu is a popup window (not drivable headless), so the drop runs the same method the menu entries call; F picks up
    await key('I'); await sleep(600); const invTexts = await texts('Inventory|slots'); await key('Escape'); await sleep(500);
    s = await state(); if (s.pauseOpen) { await key('Escape'); await sleep(400); }
    s = await state(); const hb = s.hold['core:iron_ore'] ?? 0;
    const nDrop = unwrap(await script(FIND + 'return play.call("AgentDrop", "core:iron_ore", 10)')); await sleep(1200); s = await state();
    log('after drop: ore', hb, '->', s.hold['core:iron_ore'] ?? 0, 'stackInReach', s.stackInReach, 'seated', s.seated);
    check('3.inventory-drop', Number(nDrop) === 10 && (s.hold['core:iron_ore'] ?? 0) === hb - 10, `dropped ${nDrop}; ore ${hb} -> ${s.hold['core:iron_ore'] ?? 0} (inventory page texts: ${invTexts.slice(0, 3).join(' | ')})`);
    for (let i = 0; i < 20 && !s.stackInReach; i++) { await mouseMove(0, 3); await sleep(400); s = await state(); } // look down: the stack lands a step ahead, below the eye
    const oreB4 = (s.hold['core:iron_ore'] ?? 0) + s.bag; log('stackInReach before F:', s.stackInReach);
    await key('F'); await sleep(1500); s = await state();
    check('3.pickup-with-F', (s.hold['core:iron_ore'] ?? 0) + s.bag > oreB4, `hold+bag ore ${oreB4} -> ${(s.hold['core:iron_ore'] ?? 0) + s.bag} (bag=${s.bag}) after F; seated=${s.seated}`);
    log('errors:', JSON.stringify(errors()));
  },

  // A story level driven with real keys: scripted inputs until the outcome flips. Level 06: salvage the wreck, dock, unload crystals.
  async level06() {
    await startGame(); await sleep(5000);
    const t0 = Date.now(); const trail = []; const mark = m => { trail.push(`${((Date.now() - t0) / 1000).toFixed(1)}s ${m}`); log('  @', trail[trail.length - 1]); };
    let s = await state(); log('start: scenario', s.scenario, 'tick', s.tick, 'outcome', s.outcome, 'story open?', JSON.stringify(await texts('Briefing|BRIEFING|Start|Continue|Close')).slice(0, 200));
    log('goals:', JSON.stringify(s.goals), 'wreck', JSON.stringify(s.wreck), 'station', JSON.stringify(s.station));
    // dismiss a briefing/story dialog if one is up (Enter, then Esc could open pause: check)
    if (s.paused) { await key('Enter'); await sleep(600); s = await state(); log('after Enter: paused', s.paused); }
    mark('flying to the wreck');
    await keyDown('Shift');
    for (let i = 0; i < 60; i++) {
      await script(FIND + 'return play.call("AgentFacePoint", "wreck")'); await keyDown('W'); await sleep(500); s = await state();
      if (!s.wreck || s.wreck.dist < 12) break;
    }
    await keyUp('W'); await keyUp('Shift'); await keyDown('S'); await sleep(2500); await keyUp('S');
    mark('at the wreck, dist ' + (s.wreck?.dist ?? 'gone'));
    for (let i = 0; i < 40 && (await state()).wrecksSalvaged < 1; i++) await sleep(500);
    s = await state(); mark(`wrecksSalvaged=${s.wrecksSalvaged} hold=${JSON.stringify(s.hold)}`);
    mark('flying to the station');
    for (let i = 0; i < 80 && !s.dockNear; i++) {
      await script(FIND + 'return play.call("AgentFacePoint", "station")'); await keyDown('W'); await sleep(400); s = await state();
      if (s.station && s.station.dist < 14) { await keyUp('W'); await keyDown('S'); await sleep(700); await keyUp('S'); }
    }
    await keyUp('W'); mark(`dockNear=${s.dockNear} station dist=${s.station?.dist?.toFixed(1)}`);
    for (let i = 0; i < 20 && !s.docked; i++) { await key('F'); await sleep(2500); s = await state(); }
    mark(`docked=${s.docked}`);
    await key('Comma'); await sleep(1500); s = await state(); mark(`after unload (,): hold=${JSON.stringify(s.hold)} outcome=${s.outcome} goals=${s.goals.map(g => g.id + ':' + g.status).join(',')}`);
    for (let i = 0; i < 20 && s.outcome === 'Playing'; i++) { await sleep(1000); s = await state(); }
    const total = ((Date.now() - t0) / 1000).toFixed(1);
    check('6.level06-won', s.outcome === 'Won', `outcome=${s.outcome} outcomeShown=${s.outcomeShown} in ${total} s wall clock, tick ${s.tick}; trail: ${trail.join(' | ')}`);
    const endNodes = await texts('Victory|VICTORY|Level complete|stars|Stars|Continue|Next');
    log('end screen texts:', JSON.stringify(endNodes).slice(0, 400));
    const udir = readFileSync(join(project, 'project.godot'), 'utf8').match(/custom_user_dir_name="Godot\/app_userdata\/([^"]+)"/)?.[1];
    try { log('progress.cfg:', readFileSync(join(process.env.APPDATA, 'Godot', 'app_userdata', udir, 'progress.cfg'), 'utf8').slice(0, 300)); } catch (e) { log('progress.cfg not written:', e.code); }
    log('errors:', JSON.stringify(errors()));
  },
  async story01() {
    await startGame();
    const ng = (await ui()).find(e => /^new game$/i.test(e.text ?? '')); await click(ng.name ?? ng.path); await sleep(500);
    await click('TabStory'); await sleep(400);
    const nodes = await ui(); log('buttons in story tab:', nodes.filter(e => /button/i.test(e.type ?? '') || e.text).map(e => `${e.name}=${e.text}`).filter(x => /Open|Start|Play|Level/.test(x)).join(' | ').slice(0, 400));
    await click('Level_01_first_light'); await sleep(400);
    await click('StartButton'); await sleep(7000);
    let s = await state();
    check('1.story-level-from-menu', s.scenario === '01_first_light', `scenario=${s.scenario} tick=${s.tick} seated=${s.seated} goals=${(s.goals ?? []).map(g => g.id).join(',')} paused=${s.paused}`);
    log('briefing texts:', JSON.stringify(await texts('.')).slice(0, 500));
    log('errors:', JSON.stringify(errors()));
  },
  async buildprobe() {
    await startGame(); await sleep(500);
    await click((await ui()).find(e => /^new game$/i.test(e.text ?? '')).name); await sleep(400); await click('TabSandbox'); await sleep(500);
    log('sandbox tab texts:', JSON.stringify(await texts('.')).slice(0, 500));
    await click('StartButton'); await sleep(7000);
    let s = await state(); log('scenario', s.scenario, 'tick', s.tick, 'hold', JSON.stringify(s.hold), 'paused', s.paused);
    await key('B'); await sleep(800);
    const el = (await ui()).filter(e => e.text || (e.name && !e.name.startsWith('@')));
    log('build menu elements:', el.map(e => `${e.name}${e.text ? '=' + e.text : ''}`).join(' | ').slice(0, 1800));
    const tabBtn = (await ui()).find(e => e.text === 'Structure'); await click(tabBtn.name); await sleep(500);
    log('structure tab:', JSON.stringify(await texts('.')).slice(0, 900));
    await key('Enter'); await sleep(800); s = await state(); log('after Enter: computerOpen', s.computerOpen, 'texts', JSON.stringify(await texts('Station|station|found|Found|place|Place')).slice(0, 400));
    if (s.computerOpen) { await key('Tab'); await sleep(500); }
    await mouseButton(true); await sleep(150); await mouseButton(false); await sleep(1500); s = await state();
    log('after click: station', JSON.stringify(s.station), 'hold', JSON.stringify(s.hold), 'toasts', JSON.stringify(await texts('station|Station|material|Missing|cannot|Not enough')).slice(0, 400));
    log('errors:', JSON.stringify(errors()));
  },
  async calib() {
    await startGame(); await newCampaign();
    const dirOf = async () => { const d = (await state()).deposits.sort((a, b) => a.dist - b.dist)[0]; const v = [d.cx, d.cy, d.cz]; const n = Math.hypot(...v); return v.map(x => x / n); };
    const ang = (a, b) => Math.acos(Math.max(-1, Math.min(1, a[0] * b[0] + a[1] * b[1] + a[2] * b[2]))) * 57.3;
    for (const [dx, dy] of [[100, 0], [0, 100], [-100, 0], [20, 0], [300, 0]]) {
      const a = await dirOf(); await mouseMove(dx, dy); await sleep(1500); const b = await dirOf(); await sleep(800); const c = await dirOf();
      log(`move(${dx},${dy}) turned ${ang(a, b).toFixed(1)} deg after 1.5 s, ${ang(a, c).toFixed(1)} after 2.3 s; expected ${(Math.hypot(dx, dy) * 0.0025 * 57.3).toFixed(1)}`);
    }
  },
  async aimtest() {
    await startGame(); await newCampaign();
    let s = await state(); const t = s.deposits.sort((a, b) => a.dist - b.dist)[0];
    for (let i = 0; i < 16; i++) {
      s = await state(); const d = s.deposits.find(x => x.id === t.id);
      const yaw = Math.atan2(d.cx, -d.cz) * 57.3, pitch = Math.atan2(d.cy, -d.cz) * 57.3;
      log(i, `yaw=${yaw.toFixed(1)} pitch=${pitch.toFixed(1)} cz=${d.cz.toFixed(1)} hover=${s.hover.kind}`);
      await mouseMove((yaw / 57.3 / 0.0025 * 0.2).toFixed(1), (-pitch / 57.3 / 0.0025 * 0.2).toFixed(1)); await sleep(500);
    }
  },
  // The ship computer tab strip: every tab opens by a real mouse click at its centre (not by element name), by its number key and Build by B;
  // nothing else (a research node, a page control) may take the click. Repeats at several window sizes.
  async computer() {
    await startGame();
    await newCampaign();
    const clickAt = async (x, y) => {
      await script(`var m := InputEventMouseMotion.new()
m.position = Vector2(${x}, ${y})
m.global_position = m.position
Input.parse_input_event(m)
return 1`); await sleep(120);
      await script(`var e := InputEventMouseButton.new()
e.button_index = 1
e.pressed = true
e.position = Vector2(${x}, ${y})
e.global_position = e.position
Input.parse_input_event(e)
return 1`); await sleep(60);
      await script(`var e := InputEventMouseButton.new()
e.button_index = 1
e.pressed = false
e.position = Vector2(${x}, ${y})
e.global_position = e.position
Input.parse_input_event(e)
return 1`); await sleep(250);
    };
    const rects = async () => JSON.parse(unwrap(await script(`var out := {}
for n in scene_tree.root.find_children("Tab*", "Button", true, false):
	if n.is_visible_in_tree():
		var r: Rect2 = n.get_global_rect()
		out[n.name] = [r.position.x + r.size.x / 2.0, r.position.y + r.size.y / 2.0, r.size.x, r.size.y]
return JSON.stringify(out)`)));
    const hovered = async () => String(unwrap(await script(`var h = scene_tree.root.gui_get_hovered_control()
return str(h.name) + ":" + str(h.get_class()) if h else "none"`)));
    for (const [w, h] of [[1152, 648], [1280, 720], [1920, 1080], [1024, 600], [800, 600]]) {
      await script(`scene_tree.root.size = Vector2i(${w}, ${h})
scene_tree.root.content_scale_size = Vector2i(0, 0)
return 1`); await sleep(500);
      let s = await state();
      if (s.computerOpen) { await key('Tab'); await sleep(400); }
      await key('Tab'); await sleep(500); s = await state();
      check(`3.${w}.tab-opens-computer`, s.computerOpen === true, `computerTab=${s.computerTab}`);
      const r = await rects(); const names = Object.keys(r).filter(n => /^Tab[A-Z]/.test(n) && !/Story|Campaign|Custom|Sandbox/.test(n));
      log(`${w}x${h} tabs:`, names.map(n => n + '@' + r[n].slice(0, 3).map(v => v.toFixed(0)).join('/')).join(' '));
      for (const n of names) {
        const rNow = await rects(); const [x, y] = rNow[n]; const want = n.slice(3); // positions are re-read before each click: they must not depend on the active tab
        if (Math.abs(rNow[n][0] - r[n][0]) > 1.5) log(`  LAYOUT SHIFT ${n}: ${r[n][0].toFixed(0)} -> ${rNow[n][0].toFixed(0)} (active tab ${(await state()).computerTab})`);
        const hv = await hovered();
        await clickAt(x, y); s = await state();
        const hv2 = await hovered();
        check(`3.${w}.click-${want}`, s.computerTab === want || want === 'Designer', `clicked ${x.toFixed(0)},${y.toFixed(0)} hover-before=${hv} hover-at=${hv2} computerTab=${s.computerTab}`);
      }
      await key('Tab'); await sleep(400);
      await key('B'); await sleep(500); s = await state();
      check(`3.${w}.key-B-opens-Build`, s.computerTab === 'Build', `computerTab=${s.computerTab}`);
      await key('B'); await sleep(500); s = await state();
      check(`3.${w}.key-B-closes`, !s.computerOpen, `computerOpen=${s.computerOpen}`);
    }
    log('errors:', JSON.stringify(errors()));
  },
  // Dock at a station through the ship's dock module with real keys, open the station blueprint editor, its floor plan, change something, apply, undock.
  // Run with `--scenario=sandbox_station` after the phase name.
  async stationflow() {
    await startGame(); await sleep(4000);
    let s = await state();
    check('4.station-in-scenario', !!s.station, `scenario=${s.scenario} station=${JSON.stringify(s.station)} seated=${s.seated}`);
    const bp = async op => String(unwrap(await script(FIND + `return play.call("AgentBlueprint", "${op}")`)));
    for (let i = 0; i < 80 && !s.dockNear; i++) {
      await script(FIND + 'return play.call("AgentFacePoint", "station")'); await keyDown('W'); await sleep(300); s = await state();
      if (s.station && s.station.dist < 14) { await keyUp('W'); await keyDown('S'); await sleep(500); await keyUp('S'); }
    }
    await keyUp('W'); await sleep(1500); s = await state();
    check('4.dock-near', s.dockNear, `dockNear=${s.dockNear} dist=${s.station?.dist?.toFixed(1)}`);
    for (let i = 0; i < 12 && !s.docked; i++) { await key('U'); await sleep(2500); s = await state(); }
    check('4.docked-through-the-dock-module', s.docked === true, `docked=${s.docked}`);
    await script(FIND + `return play.call("AgentOpenStationBlueprint", ${s.station.id})`); await sleep(1500);
    let d = await bp('state');
    check('4.editor-open', /unknown op/.test(d) === false && d !== 'closed', d.slice(0, 160));
    d = await bp('place'); check('4.place', /dirty=True/.test(d) && /added=1/.test(d), d.slice(0, 200));
    d = await bp('floor'); check('4.floor-plan-opens', /floor=\d/.test(d), d.slice(0, 200));
    await sleep(800); d = await bp('back'); check('4.floor-plan-closes', /floor=none/.test(d), d.slice(0, 200));
    d = await bp('apply'); await sleep(2000);
    d = String(unwrap(await script(FIND + 'return play.call("BlueprintState")')));
    check('4.applied', /dirty=False/.test(d) && /added=0/.test(d), d.slice(0, 200));
    await key('Escape'); await sleep(800); s = await state(); log('after Escape: paused', s.paused);
    if (s.paused) { await key('Escape'); await sleep(800); }
    for (let i = 0; i < 6 && (await state()).docked; i++) { await key('U'); await sleep(2500); }
    s = await state(); check('4.undocked', s.docked === false, `docked=${s.docked}`);
    const errs = errors(); check('4.no-errors-in-log', errs.length === 0, JSON.stringify(errs).slice(0, 400));
  },
  // Regression for "cannot leave the pilot seat while docked": dock, press F (must stand up and stay docked), F at the seat (sit again), U (undock).
  // Run with `--scenario=sandbox_station` after the phase name.
  async standdocked() {
    await startGame(); await sleep(4000);
    let s = await state();
    check('5.seated-at-start', s.seated === true, `seated=${s.seated}`);
    for (let i = 0; i < 80 && !s.dockNear; i++) {
      await script(FIND + 'return play.call("AgentFacePoint", "station")'); await keyDown('W'); await sleep(300); s = await state();
      if (s.station && s.station.dist < 14) { await keyUp('W'); await keyDown('S'); await sleep(500); await keyUp('S'); }
    }
    await keyUp('W'); await sleep(1500); s = await state();
    check('5.dock-near', s.dockNear, `dockNear=${s.dockNear} dist=${s.station?.dist?.toFixed(1)}`);
    for (let i = 0; i < 12 && !s.docked; i++) { await key('U'); await sleep(2500); s = await state(); }
    check('5.docked', s.docked === true, `docked=${s.docked}`);
    await key('F'); await sleep(1500); s = await state();
    check('5.F-stands-up', s.seated === false, `seated=${s.seated}`);
    check('5.still-docked-after-standing-up', s.docked === true, `docked=${s.docked}`);
    await key('F'); await sleep(1500); s = await state();
    check('5.F-sits-again', s.seated === true && s.docked === true, `seated=${s.seated} docked=${s.docked}`);
    await key('F'); await sleep(1500); s = await state();
    check('5.F-again-stands-and-stays-docked', s.seated === false && s.docked === true, `seated=${s.seated} docked=${s.docked}`);
    await key('F'); await sleep(1500);
    for (let i = 0; i < 6 && (await state()).docked; i++) { await key('U'); await sleep(2500); }
    s = await state(); check('5.U-undocks', s.docked === false, `docked=${s.docked}`);
    const errs = errors(); check('5.no-errors-in-log', errs.length === 0, JSON.stringify(errs).slice(0, 400));
  },
  // A first-time-player tour for the simulated playtest study: every screen a new campaign shows in its first minutes, with the visible texts of each recorded
  // (tour.json in the out dir) and, with SF_WINDOWED=1, a screenshot of each (primary monitor, one short window, see startGame).
  async tour() {
    const rec = [];
    const windowed = process.env.SF_WINDOWED === '1';
    const note = async name => { const t = await texts('.'); rec.push({ name, texts: t }); writeFileSync(join(outDir, 'tour.json'), JSON.stringify(rec, null, 1)); log(`TEXTS ${name} (${t.length}): ` + JSON.stringify(t).slice(0, 1400)); };
    const snap = async name => { await note(name); if (!windowed) return; await sleep(400); const p = await shot(name); if (typeof p === 'string' && existsSync(p)) copyFileSync(p, join(outDir, name + '.png')); };
    await startGame();
    await snap('01-main-menu');
    const ng = (await ui()).find(e => /^(new game|nueva partida)$/i.test(e.text ?? '')); await click(ng.name ?? ng.path); await sleep(500);
    await snap('02-new-game-story-tab');
    await click('TabCampaign'); await sleep(400); await snap('03-new-game-campaign-tab');
    await input({ type: 'click_element', element: 'SeedField' }, { type: 'text', text: process.env.SF_SEED ?? '20261121' });
    await click('StartButton'); await sleep(5000);
    let s = await state();
    log('start state', JSON.stringify({ seated: s.seated, tick: s.tick, paused: s.paused, scenario: s.scenario, hold: s.hold }));
    await snap('04-campaign-start-seated');
    await sleep(15000); await snap('05-after-15s');
    await keyDown('W'); await sleep(2500); await keyUp('W'); await snap('06-flying');
    await key('K'); await sleep(1200); await snap('07-scan');
    // fly to the nearest iron deposit, mine for a while
    s = await state(); const iron = s.deposits.filter(d => d.item === 'core:iron_ore').sort((a, b) => a.dist - b.dist)[0];
    await key('1'); await sleep(300);
    for (let i = 0; i < 40; i++) {
      await aimAt(iron.id, 3); s = await state(); const d = s.deposits.find(x => x.id === iron.id);
      if (d.inRange) break;
      await keyDown('W'); await sleep(d.dist > 40 ? 2500 : 900); await keyUp('W'); await sleep(300);
    }
    await keyDown('S'); await sleep(1500); await keyUp('S');
    await aimAt(iron.id, 1.5);
    await mouseButton(true); await sleep(6000); await snap('08-mining'); await mouseButton(false);
    await keyDown('Alt'); await sleep(300);
    for (let i = 0; i < 8; i++) { await script(FIND + 'return play.call("AgentFaceBench")'); await sleep(250); }
    await snap('09-bench-look'); await key('F'); await sleep(900); await snap('10-bench-panel');
    await keyUp('Alt'); await key('Escape'); await sleep(600);
    s = await state(); if (s.pauseOpen) { await key('Escape'); await sleep(400); }
    await key('Tab'); await sleep(900);
    for (const t of ['Map', 'Research', 'Inventory', 'Build', 'Info', 'Systems', 'Settings', 'Stats']) { await click('Tab' + t).catch(() => {}); await sleep(700); await snap('11-computer-' + t.toLowerCase()); }
    await key('Tab'); await sleep(500);
    await key('B'); await sleep(700); await snap('12-build-menu');
    for (const tb of ['Logistics', 'Production', 'Defence', 'Structure']) { const b = (await ui()).find(e => e.text === tb); if (b) { await click(b.name ?? b.path); await sleep(500); await snap('13-build-' + tb.toLowerCase()); } }
    await key('Escape'); await sleep(500);
    s = await state(); if (s.computerOpen) { await key('Tab'); await sleep(400); }
    await key('F'); await sleep(1200); await snap('14-stood-up');
    await key('Escape'); await sleep(800); await snap('15-pause-menu');
    log('errors:', JSON.stringify(errors()));
  },
  // The station tour (run with `--scenario=sandbox_station` after the phase name): dock, the ship computer's docked tabs, the blueprint editor, its floor plan, and the
  // designer. Same recording as `tour` (texts always, screenshots with SF_WINDOWED=1).
  async tour2() {
    const rec = [];
    const windowed = process.env.SF_WINDOWED === '1';
    const note = async name => { const t = await texts('.'); rec.push({ name, texts: t }); writeFileSync(join(outDir, 'tour2.json'), JSON.stringify(rec, null, 1)); log(`TEXTS ${name} (${t.length}): ` + JSON.stringify(t).slice(0, 1200)); };
    const snap = async name => { await note(name); if (!windowed) return; await sleep(400); const p = await shot(name); if (typeof p === 'string' && existsSync(p)) copyFileSync(p, join(outDir, name + '.png')); };
    await startGame(); await sleep(4000);
    let s = await state();
    await snap('21-station-scenario-start');
    for (let i = 0; i < 80 && !s.dockNear; i++) {
      await script(FIND + 'return play.call("AgentFacePoint", "station")'); await keyDown('W'); await sleep(300); s = await state();
      if (s.station && s.station.dist < 14) { await keyUp('W'); await keyDown('S'); await sleep(500); await keyUp('S'); }
    }
    await keyUp('W'); await sleep(1500); s = await state();
    await snap('22-near-dock-port');
    for (let i = 0; i < 12 && !s.docked; i++) { await key('U'); await sleep(2500); s = await state(); }
    log('docked', s.docked);
    await sleep(1500); await snap('23-docked');
    await key('Tab'); await sleep(900);
    for (const t of ['Designer', 'Build', 'Inventory']) { await click('Tab' + t).catch(() => {}); await sleep(900); await snap('24-docked-computer-' + t.toLowerCase()); }
    await key('Tab'); await sleep(500);
    await script(FIND + `return play.call("AgentOpenStationBlueprint", ${s.station.id})`); await sleep(1800);
    await snap('25-blueprint-editor');
    const bp = async op => String(unwrap(await script(FIND + `return play.call("AgentBlueprint", "${op}")`)));
    log('place:', (await bp('place')).slice(0, 200)); await sleep(600); await snap('26-blueprint-placed');
    log('floor:', (await bp('floor')).slice(0, 200)); await sleep(900); await snap('27-floor-plan');
    log('back:', (await bp('back')).slice(0, 200)); await sleep(500);
    log('apply:', (await bp('apply')).slice(0, 200)); await sleep(2000); await snap('28-after-apply');
    log('errors:', JSON.stringify(errors()));
  },
  // Story level 01 from the menu: briefing, first goals; sandbox: build menu with free build.
  async tour3() {
    const rec = [];
    const windowed = process.env.SF_WINDOWED === '1';
    const note = async name => { const t = await texts('.'); rec.push({ name, texts: t }); writeFileSync(join(outDir, 'tour3.json'), JSON.stringify(rec, null, 1)); log(`TEXTS ${name} (${t.length}): ` + JSON.stringify(t).slice(0, 1500)); };
    const snap = async name => { await note(name); if (!windowed) return; await sleep(400); const p = await shot(name); if (typeof p === 'string' && existsSync(p)) copyFileSync(p, join(outDir, name + '.png')); };
    await startGame();
    const ng = (await ui()).find(e => /^(new game|nueva partida)$/i.test(e.text ?? '')); await click(ng.name ?? ng.path); await sleep(500);
    await click('TabStory'); await sleep(500); await snap('31-story-list');
    await click('Level_01_first_light'); await sleep(400); await snap('32-story-level-card');
    await click('StartButton'); await sleep(6000); await snap('33-story-briefing');
    await key('Enter'); await sleep(1200); await snap('34-story-after-briefing');
    await key('Tab'); await sleep(800); await click('TabInfo').catch(() => {}); await sleep(800); await snap('35-story-goals-info'); await key('Tab'); await sleep(400);
    log('errors:', JSON.stringify(errors()));
  },
  async explore() {
    await startGame();
    log('menu:', (await ui()).filter(e => e.text).map(e => `${e.name}=${e.text}`).join(' | '));
    await newCampaign();
    log('props:', JSON.stringify(await script(`var n = scene_tree.current_scene
var o := []
for p in n.get_property_list():
	if p.name.begins_with("_") or p.name[0] == p.name[0].to_lower(): o.append(p.name)
return [n.name, o.size(), o.slice(0, 120)]`)).slice(0, 2500));
    log('errors:', JSON.stringify(errors()));
  },
};

try {
  if (!phases[phase]) throw new Error('unknown phase ' + phase + ' (' + Object.keys(phases).join(', ') + ')');
  await phases[phase]();
  log(`phase ${phase} done in ${secs()} s`);
} catch (e) { log('PHASE FAILED:', e.message); process.exitCode = 1; }
finally { try { await tool('stop_project', {}); } catch { /* ignore */ } try { game?.kill(); } catch { /* already gone */ } srv.kill(); releaseWindowLock(); }
