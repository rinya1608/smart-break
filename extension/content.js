"use strict";

let lastState;
let checkTimer = null;

function readState() {
    return SmartBreakMeeting.read(document);
}

function publishChange() {
    const state = readState();
    if (state === lastState) return;
    chrome.runtime.sendMessage({ type: "smartbreak.tabChanged" }).then(() => {
        lastState = state;
    }).catch(() => {
        // The extension may have been reloaded while this tab was open.
    });
}

chrome.runtime.onMessage.addListener((message, _sender, sendResponse) => {
    if (message?.type === "smartbreak.readTab") {
        sendResponse({ state: readState() });
    }
});

const observer = new MutationObserver(() => {
    if (checkTimer !== null) return;
    checkTimer = setTimeout(() => {
        checkTimer = null;
        publishChange();
    }, 350);
});
observer.observe(document.documentElement, {
    subtree: true,
    childList: true,
    characterData: true,
    attributes: true,
    attributeFilter: ["aria-label", "aria-labelledby", "aria-hidden", "aria-disabled", "title", "hidden", "class"]
});
window.addEventListener("pageshow", publishChange);
publishChange();
