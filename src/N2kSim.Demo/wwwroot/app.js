"use strict";

const STORAGE_KEY = "n2ksim.display-wall.v1";
const STALE_AFTER_MS = 10000;
const layoutSize = { single: 1, dual: 2, triple: 3 };

const elements = {
  grid: document.querySelector("#displayGrid"),
  empty: document.querySelector("#emptyState"),
  edit: document.querySelector("#editButton"),
  editActions: document.querySelector("#editActions"),
  add: document.querySelector("#addDisplayButton"),
  reset: document.querySelector("#resetButton"),
  theme: document.querySelector("#themeButton"),
  browserStatus: document.querySelector("#browserStatus"),
  producerStatus: document.querySelector("#producerStatus"),
  frameCount: document.querySelector("#frameCount"),
  lastUpdate: document.querySelector("#lastUpdate"),
  dialog: document.querySelector("#configDialog"),
  form: document.querySelector("#configForm"),
  layout: document.querySelector("#layoutSelect"),
  selectors: document.querySelector("#fieldSelectors"),
};

const defaultConfig = () => ({
  version: 1,
  theme: "night",
  displays: [
    { id: crypto.randomUUID(), layout: "single", fields: ["boatSpeed"] },
    { id: crypto.randomUUID(), layout: "dual", fields: ["apparentWindSpeed", "apparentWindAngle"] },
    { id: crypto.randomUUID(), layout: "dual", fields: ["trueWindSpeed", "trueWindAngle"] },
    { id: crypto.randomUUID(), layout: "triple", fields: ["heading", "depth", "sog"] },
  ],
});

let fields = [];
let config = loadConfig();
let readings = new Map();
let gatewayStatus = null;
let editing = false;
let editingDisplayId = null;
let reconnectTimer = null;

function loadConfig() {
  try {
    const saved = JSON.parse(localStorage.getItem(STORAGE_KEY));
    if (saved?.version !== 1 || !Array.isArray(saved.displays) || !["day", "night"].includes(saved.theme))
      return defaultConfig();

    const displays = saved.displays
      .filter(item => item && typeof item.id === "string" && layoutSize[item.layout] && Array.isArray(item.fields))
      .map(item => ({
        id: item.id,
        layout: item.layout,
        fields: item.fields.slice(0, layoutSize[item.layout]),
      }));
    return { version: 1, theme: saved.theme, displays };
  } catch {
    return defaultConfig();
  }
}

function saveConfig() {
  localStorage.setItem(STORAGE_KEY, JSON.stringify(config));
}

async function initialize() {
  try {
    const response = await fetch("/api/fields");
    if (!response.ok)
      throw new Error(`Field request failed: ${response.status}`);
    fields = await response.json();
  } catch {
    fields = [
      { key: "boatSpeed", label: "BOAT SPEED", unit: "kn", precision: 1 },
      { key: "heading", label: "HEADING", unit: "°T", precision: 0 },
    ];
  }

  normalizeConfig();
  applyTheme();
  render();
  connect();
  setInterval(refreshFreshness, 1000);
}

function normalizeConfig() {
  const validKeys = new Set(fields.map(field => field.key));
  const fallback = fields[0]?.key ?? "boatSpeed";
  for (const display of config.displays) {
    const required = layoutSize[display.layout];
    display.fields = display.fields.filter(key => validKeys.has(key)).slice(0, required);
    while (display.fields.length < required)
      display.fields.push(fallback);
  }
  saveConfig();
}

function connect() {
  clearTimeout(reconnectTimer);
  setBrowserStatus(false);
  const protocol = location.protocol === "https:" ? "wss:" : "ws:";
  const socket = new WebSocket(`${protocol}//${location.host}/ws`);

  socket.addEventListener("open", () => setBrowserStatus(true));
  socket.addEventListener("message", event => {
    const message = JSON.parse(event.data);
    if (message.type === "snapshot") {
      readings = new Map((message.readings ?? []).map(reading => [reading.key, reading]));
      gatewayStatus = message.status;
    } else if (message.type === "update") {
      for (const reading of message.readings ?? [])
        readings.set(reading.key, reading);
      gatewayStatus = message.status ?? gatewayStatus;
    } else if (message.type === "status") {
      gatewayStatus = message.status;
    }
    updateStatus();
    renderValues();
  });
  socket.addEventListener("close", () => {
    setBrowserStatus(false);
    gatewayStatus = { ...gatewayStatus, producerConnected: false };
    updateStatus();
    refreshFreshness();
    reconnectTimer = setTimeout(connect, 1500);
  });
  socket.addEventListener("error", () => socket.close());
}

function setBrowserStatus(connected) {
  elements.browserStatus.classList.toggle("status-live", connected);
  elements.browserStatus.classList.toggle("status-warn", !connected);
  elements.browserStatus.lastChild.textContent = connected ? "DISPLAY LINK" : "LINK RETRY";
}

function updateStatus() {
  const connected = Boolean(gatewayStatus?.producerConnected);
  elements.producerStatus.classList.toggle("status-live", connected);
  elements.producerStatus.classList.toggle("status-warn", !connected);
  elements.producerStatus.lastChild.textContent = connected ? "GATEWAY LIVE" : "GATEWAY IDLE";
  elements.frameCount.textContent = `${gatewayStatus?.framesReceived ?? 0} FRAMES`;
}

function render() {
  document.body.classList.toggle("editing", editing);
  elements.edit.textContent = editing ? "DONE EDITING" : "EDIT DISPLAYS";
  elements.editActions.hidden = !editing;
  elements.empty.hidden = config.displays.length > 0;
  elements.grid.replaceChildren(...config.displays.map((display, index) => createDisplay(display, index)));
  renderValues();
}

function createDisplay(display, index) {
  const instrument = document.createElement("article");
  instrument.className = "instrument";
  instrument.dataset.displayId = display.id;

  const tools = document.createElement("div");
  tools.className = "instrument-tools";
  tools.append(
    toolButton("←", "Move display left", () => moveDisplay(index, -1), index === 0),
    toolButton("→", "Move display right", () => moveDisplay(index, 1), index === config.displays.length - 1),
    toolButton("CONFIGURE", "Configure display", () => openConfiguration(display.id)),
    toolButton("REMOVE", "Remove display", () => removeDisplay(display.id), false, true),
  );

  const screen = document.createElement("div");
  screen.className = `instrument-screen layout-${display.layout}`;
  for (const key of display.fields)
    screen.append(createDataCell(key));

  instrument.append(tools, screen);
  return instrument;
}

function createDataCell(key) {
  const definition = fields.find(field => field.key === key) ?? { key, label: key, unit: "", precision: 1 };
  const cell = document.createElement("div");
  cell.className = "data-cell stale";
  cell.dataset.fieldKey = key;

  const label = document.createElement("span");
  label.className = "data-label";
  label.textContent = definition.label;

  const line = document.createElement("div");
  line.className = "data-value-line";
  const value = document.createElement("span");
  value.className = "data-value";
  value.textContent = "---";
  const unit = document.createElement("span");
  unit.className = "data-unit";
  unit.textContent = definition.unit;
  line.append(value, unit);
  cell.append(label, line);
  return cell;
}

function toolButton(text, label, action, disabled = false, danger = false) {
  const button = document.createElement("button");
  button.type = "button";
  button.className = `tool-button${danger ? " tool-button-danger" : ""}`;
  button.textContent = text;
  button.ariaLabel = label;
  button.disabled = disabled;
  button.addEventListener("click", action);
  return button;
}

function renderValues() {
  let newest = null;
  document.querySelectorAll(".data-cell").forEach(cell => {
    const reading = readings.get(cell.dataset.fieldKey);
    const value = cell.querySelector(".data-value");
    if (!reading) {
      value.textContent = "---";
      cell.classList.add("stale");
      return;
    }

    value.textContent = reading.text ?? Number(reading.value).toFixed(reading.precision);
    const updated = Date.parse(reading.updatedAtUtc);
    cell.dataset.updatedAt = String(updated);
    const stale = !gatewayStatus?.producerConnected || Date.now() - updated > STALE_AFTER_MS;
    cell.classList.toggle("stale", stale);
    if (!newest || updated > newest)
      newest = updated;
  });

  elements.lastUpdate.textContent = newest
    ? `LAST DATA ${new Date(newest).toLocaleTimeString()}`
    : "WAITING FOR PLAYBACK";
}

function refreshFreshness() {
  document.querySelectorAll(".data-cell").forEach(cell => {
    const updated = Number(cell.dataset.updatedAt);
    cell.classList.toggle(
      "stale",
      !updated || !gatewayStatus?.producerConnected || Date.now() - updated > STALE_AFTER_MS,
    );
  });
}

function moveDisplay(index, direction) {
  const target = index + direction;
  if (target < 0 || target >= config.displays.length)
    return;
  [config.displays[index], config.displays[target]] = [config.displays[target], config.displays[index]];
  saveConfig();
  render();
}

function removeDisplay(id) {
  config.displays = config.displays.filter(display => display.id !== id);
  saveConfig();
  render();
}

function openConfiguration(id) {
  const display = config.displays.find(item => item.id === id);
  if (!display)
    return;
  editingDisplayId = id;
  elements.layout.value = display.layout;
  renderFieldSelectors(display.fields);
  elements.dialog.showModal();
}

function renderFieldSelectors(selectedFields) {
  const count = layoutSize[elements.layout.value];
  const selectors = [];
  for (let index = 0; index < count; index++) {
    const wrapper = document.createElement("label");
    wrapper.className = "form-field";
    const label = document.createElement("span");
    label.textContent = `Field ${index + 1}`;
    const select = document.createElement("select");
    select.dataset.fieldIndex = String(index);
    for (const field of fields) {
      const option = document.createElement("option");
      option.value = field.key;
      option.textContent = `${field.label}${field.unit ? ` (${field.unit})` : ""}`;
      option.selected = field.key === selectedFields[index];
      select.append(option);
    }
    wrapper.append(label, select);
    selectors.push(wrapper);
  }
  elements.selectors.replaceChildren(...selectors);
}

function applyTheme() {
  document.body.classList.toggle("theme-day", config.theme === "day");
  document.body.classList.toggle("theme-night", config.theme === "night");
  elements.theme.textContent = config.theme === "night" ? "DAY MODE" : "NIGHT MODE";
}

elements.edit.addEventListener("click", () => {
  editing = !editing;
  render();
});

elements.add.addEventListener("click", () => {
  const fallback = fields[0]?.key ?? "boatSpeed";
  const display = { id: crypto.randomUUID(), layout: "single", fields: [fallback] };
  config.displays.push(display);
  saveConfig();
  render();
  openConfiguration(display.id);
});

elements.reset.addEventListener("click", () => {
  config = defaultConfig();
  saveConfig();
  applyTheme();
  render();
});

elements.theme.addEventListener("click", () => {
  config.theme = config.theme === "night" ? "day" : "night";
  saveConfig();
  applyTheme();
});

elements.layout.addEventListener("change", () => {
  const selected = [...elements.selectors.querySelectorAll("select")].map(select => select.value);
  renderFieldSelectors(selected);
});

elements.form.addEventListener("submit", event => {
  if (event.submitter?.value !== "default")
    return;
  event.preventDefault();
  const display = config.displays.find(item => item.id === editingDisplayId);
  if (!display)
    return;
  display.layout = elements.layout.value;
  display.fields = [...elements.selectors.querySelectorAll("select")].map(select => select.value);
  saveConfig();
  elements.dialog.close();
  render();
});

initialize();
