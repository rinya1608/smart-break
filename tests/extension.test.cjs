const assert = require("node:assert/strict");
const { createHash } = require("node:crypto");
const { readFileSync } = require("node:fs");
const { test } = require("node:test");
const { runInNewContext } = require("node:vm");
const { classify } = require("../extension/meeting.js");
const manifest = require("../extension/manifest.json");

const button = (names, identifiers = [], disabled = false) => ({ names, identifiers, disabled });

test("the meeting control stays sufficient when mic and camera are off", () => {
    assert.equal(classify([button(["Покинуть встречу"]), button(["Включить камеру"])]), "meeting");
    assert.equal(classify([button(["Leave call (Ctrl+Shift+H)"])]), "meeting");
    assert.equal(classify([button([], ["call-hangup-button"])]), "meeting");
});

test("join, waiting room and ordinary open pages are distinct from a call", () => {
    assert.equal(classify([button(["Присоединиться"])]), "joining");
    assert.equal(classify([], ["Дождитесь разрешения модератора"]), "joining");
    assert.equal(classify([button(["Присоединиться"], [], true)]), "idle");
    assert.equal(classify([button(["Настройки"]), button(["Выйти из аккаунта"])]), "idle");
});

test("unpacked extension id agrees with the native host and site permission is optional", () => {
    const digest = createHash("sha256").update(Buffer.from(manifest.key, "base64")).digest("hex");
    const id = digest.slice(0, 32).replace(/./g, c => String.fromCharCode(97 + parseInt(c, 16)));
    const registration = readFileSync("src/SmartBreak.App/BrowserRegistration.cs", "utf8");
    assert.ok(registration.includes("chrome-extension://" + id + "/"));
    assert.deepEqual(manifest.optional_host_permissions, ["https://*.ktalk.ru/*"]);
    assert.equal(manifest.host_permissions, undefined);
    assert.equal(manifest.content_scripts, undefined);
});

test("the browser displays SmartBreak as the extension name", () => {
    assert.equal(manifest.name, "SmartBreak");
    assert.equal(manifest.action.default_title, "SmartBreak");
    assert.match(readFileSync("extension/popup.html", "utf8"), /<title>SmartBreak<\/title>/);
});

test("the browser protects an active meeting in a background tab and joining only in the foreground", async () => {
    let activeWindow = true;
    const site = "https://example.ktalk.ru/*";
    let origins = [];
    let registered;
    let tabs = [{ id: 1, active: true, windowId: 7 }, { id: 2, active: false, windowId: 7 }];
    const states = new Map([[1, "joining"], [2, "meeting"]]);
    const event = { addListener() {} };
    const chrome = {
        tabs: {
            query: async ({ url }) => {
                assert.deepEqual(Array.from(url), [site]);
                return tabs;
            },
            sendMessage: async id => ({ state: states.get(id) }),
            onActivated: event, onRemoved: event, onUpdated: event
        },
        windows: {
            getLastFocused: async () => ({ id: 7, focused: activeWindow }),
            onFocusChanged: event
        },
        permissions: { getAll: async () => ({ origins }), onAdded: event, onRemoved: event },
        scripting: {
            getRegisteredContentScripts: async () => registered ? [registered] : [],
            registerContentScripts: async ([script]) => { registered = script; },
            unregisterContentScripts: async () => { registered = undefined; }
        },
        runtime: { onMessage: event, onStartup: event, onInstalled: event }
    };
    const script = readFileSync("extension/worker.js", "utf8");
    const sites = readFileSync("extension/sites.js", "utf8");
    const readMeeting = runInNewContext(sites + "\n" + script + "\nreadMeeting;", {
        chrome, importScripts() {}, setInterval() {}
    });
    assert.equal(await readMeeting(), "idle");
    assert.equal(registered, undefined);

    origins = ["https://*.ktalk.ru/*", "https://ktalk.ru.example/*", site];
    assert.equal(await readMeeting(), "meeting");
    assert.deepEqual(Array.from(registered.matches), [site]);
    tabs = tabs.filter(tab => tab.id !== 2);
    assert.equal(await readMeeting(), "joining");
    activeWindow = false;
    assert.equal(await readMeeting(), "idle");
    origins = [];
    assert.equal(await readMeeting(), "idle");
    assert.equal(registered, undefined);
});
