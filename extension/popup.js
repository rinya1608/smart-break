"use strict";

const connection = document.querySelector("#connection");
const meeting = document.querySelector("#meeting");
const allowSite = document.querySelector("#allow-site");
const siteStatus = document.querySelector("#site-status");

async function showSitePermission() {
    const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
    const site = talkSitePattern(tab?.url);
    if (!site) return;

    const permission = { origins: [site] };
    if (await chrome.permissions.contains(permission)) return;

    allowSite.hidden = false;
    allowSite.addEventListener("click", async () => {
        try {
            if (await chrome.permissions.request(permission)) {
                allowSite.hidden = true;
                siteStatus.textContent = "Доступ разрешён. Обнови вкладку Толка.";
            }
        } catch {
            siteStatus.textContent = "Не удалось разрешить доступ к сайту.";
        }
    });
}

async function refresh() {
    try {
        const status = await chrome.runtime.sendMessage({ type: "smartbreak.status" });
        connection.textContent = status?.connected
            ? "Связь с приложением установлена."
            : "Запусти SmartBreak и проверь регистрацию расширения.";
        meeting.hidden = !status?.connected;
        meeting.textContent = { meeting: "Идёт встреча.", joining: "Подключение к встрече.", idle: "Встречи нет." }[status?.meetingState] ?? "";
    } catch {
        connection.textContent = "Не удалось проверить связь с приложением.";
        meeting.hidden = true;
    }
}

refresh();
showSitePermission().catch(() => {
    siteStatus.textContent = "Не удалось проверить доступ к сайту.";
});
setInterval(refresh, 2000);
