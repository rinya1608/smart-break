"use strict";

importScripts("sites.js");

const nativeHost = "ru.smartbreak.ktalk";
const scriptId = "talk-meetings";
const currentTabs = new Map();
let lastSiteList;
let port;
let sourceIdPromise;
let debounce;
let running = false;
let rerun = false;
let connected = false;
let meetingState = "idle";

function sourceId() {
    sourceIdPromise ??= (async () => {
        const saved = await chrome.storage.local.get("sourceId");
        if (typeof saved.sourceId === "string") return saved.sourceId;
        const sourceId = crypto.randomUUID();
        await chrome.storage.local.set({ sourceId });
        return sourceId;
    })().catch(error => {
        sourceIdPromise = undefined;
        throw error;
    });
    return sourceIdPromise;
}

function nativePort() {
    if (port) return port;
    const connection = chrome.runtime.connectNative(nativeHost);
    port = connection;
    connection.onMessage.addListener(message => { connected = message?.connected === true; });
    connection.onDisconnect.addListener(() => {
        void chrome.runtime.lastError;
        if (port === connection) port = undefined;
        connected = false;
    });
    return connection;
}

async function tabState(tab) {
    const previous = currentTabs.get(tab.id);
    let response;
    try {
        response = await chrome.tabs.sendMessage(tab.id, { type: "smartbreak.readTab" }, { frameId: 0 });
    } catch {
        // Navigation or a browser reload can temporarily leave a tab without a content script.
    }

    const now = Date.now();
    const next = response?.state;
    let snapshot = { state: next ?? "idle", checkedAt: now };
    if (previous?.state === "meeting" && (next === undefined || next === "idle") &&
        now - previous.checkedAt < 4000) {
        snapshot = previous;
    }
    currentTabs.set(tab.id, snapshot);
    return snapshot.state;
}

async function updateMeetingScript(sites) {
    const siteList = sites.join(" ");
    if (siteList === lastSiteList) return;

    const [existing] = await chrome.scripting.getRegisteredContentScripts({ ids: [scriptId] });
    if (sites.length === 0) {
        if (existing) await chrome.scripting.unregisterContentScripts({ ids: [scriptId] });
    } else if (existing) {
        if (existing.matches.slice().sort().join(" ") !== siteList) {
            await chrome.scripting.updateContentScripts([{ id: scriptId, matches: sites }]);
        }
    } else {
        await chrome.scripting.registerContentScripts([{
            id: scriptId, matches: sites, js: ["meeting.js", "content.js"], runAt: "document_idle"
        }]);
    }
    lastSiteList = siteList;
}

async function readMeeting() {
    const { origins = [] } = await chrome.permissions.getAll();
    const sites = origins.filter(origin => talkSitePattern(origin) === origin).sort();
    await updateMeetingScript(sites);
    const tabs = sites.length ? await chrome.tabs.query({ url: sites }) : [];
    const open = new Set(tabs.map(tab => tab.id));
    for (const id of currentTabs.keys()) {
        if (!open.has(id)) currentTabs.delete(id);
    }

    const states = await Promise.all(tabs.map(tabState));
    if (states.includes("meeting")) return "meeting";
    const focused = await chrome.windows.getLastFocused();
    return tabs.some((tab, index) => tab.active && focused.focused && focused.id === tab.windowId &&
        states[index] === "joining") ? "joining" : "idle";
}

async function report() {
    if (running) {
        rerun = true;
        return;
    }
    running = true;
    try {
        do {
            rerun = false;
            meetingState = await readMeeting();
            const source = await sourceId();
            nativePort().postMessage({ source, state: meetingState });
        } while (rerun);
    } catch {
        connected = false;
    } finally {
        running = false;
    }
}

function later() {
    clearTimeout(debounce);
    debounce = setTimeout(report, 150);
}

chrome.runtime.onMessage.addListener((message, sender, sendResponse) => {
    if (message?.type === "smartbreak.tabChanged" && sender.frameId === 0 && talkSitePattern(sender.url)) {
        later();
        sendResponse({ received: true });
    }
    if (message?.type === "smartbreak.status" && sender.url === chrome.runtime.getURL("popup.html")) {
        sendResponse({ connected, meetingState });
        later();
    }
});

chrome.tabs.onActivated.addListener(later);
chrome.tabs.onRemoved.addListener(later);
chrome.tabs.onUpdated.addListener((id, change, tab) => {
    if (currentTabs.has(id) || talkSitePattern(tab.url)) later();
});
chrome.permissions.onAdded.addListener(report);
chrome.permissions.onRemoved.addListener(report);
chrome.windows.onFocusChanged.addListener(later);
chrome.runtime.onStartup.addListener(later);
chrome.runtime.onInstalled.addListener(later);
setInterval(report, 5000);
report();
