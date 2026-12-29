const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');

const file = path.join(__dirname, '..', 'client', 'client.js');
let loaded;
const sandbox = {
  window: { __ModuleLoader__: { load(definition) { loaded = definition; } } },
  document: { body: {}, documentElement: {}, createElement() { return { style: {}, setAttribute() {}, select() {}, remove() {} }; }, execCommand() { return true; } },
  navigator: { clipboard: { writeText: async () => {} } },
  console,
  setTimeout,
  clearTimeout,
};
vm.runInNewContext(fs.readFileSync(file, 'utf8'), sandbox, { filename: file });
if (!loaded) throw new Error('Module did not call window.__ModuleLoader__.load');
if (loaded.id !== 'dsh-plugin-solidworks') throw new Error('Unexpected module id ' + loaded.id);

const react = {
  createElement(type, props, ...children) { return { type, props, children }; },
  Fragment: 'Fragment',
  useState(initial) { return [initial, () => {}]; },
  useEffect() {},
  useRef(initial) { return { current: initial }; },
  useCallback(fn) { return fn; },
};
const mod = loaded.factory((name) => {
  if (name === 'react') return react;
  if (name === 'react-dom') return { createPortal: (node) => node };
  throw new Error('Unexpected require: ' + name);
});

const registrations = [];
const effects = [];
let selectedPanel = 'sentinel';
mod.apply({
  slots: {
    inject(name, callback) {
      const off = callback();
      return typeof off === 'function' ? off : () => {};
    },
    register(options, component) {
      registrations.push({ options, component });
      return () => {};
    },
  },
  inject(names, callback) {
    callback({ layout: { panelInfo: { getSnapshot: () => ({ activePanelId: 'solidworks' }) }, selectPanel: (id) => { selectedPanel = id; } }, effect: (fn) => effects.push(fn) });
  },
  effect(fn) { const dispose = fn(); if (typeof dispose === 'function') effects.push(dispose); },
});

const sidebar = registrations.find((entry) => entry.options.name === 'sidebar.panellist');
const main = registrations.find((entry) => entry.options.name === 'main');
if (!sidebar || sidebar.options.id !== 'solidworks' || typeof sidebar.options.label !== 'function' || sidebar.options.label() !== 'SolidWorks') {
  throw new Error('Sidebar registration is not correct');
}
if (!main || main.options.key !== 'solidworks') throw new Error('Main panel registration is not correct');
if (mod.inject.join(',') !== 'slots') throw new Error('Unexpected client inject list');
const icon = sidebar.component({ size: 18 });
const iconSvg = icon && typeof icon.type === 'function' ? icon.type(icon.props) : icon;
if (!iconSvg || iconSvg.type !== 'svg') throw new Error('Sidebar icon did not render to svg');
const page = main.component({});
if (!page || page.type !== 'Fragment') throw new Error('Main panel component did not return a fragment');
console.log(JSON.stringify({
  loadedId: loaded.id,
  name: mod.name,
  inject: mod.inject,
  registrations: registrations.map((r) => ({ name: r.options.name, id: r.options.id, key: r.options.key, order: r.options.order, label: r.options.label?.() })),
  sidebarIcon: `${iconSvg.props.width}x${iconSvg.props.height}`,
}, null, 2));
for (const dispose of effects) dispose();
