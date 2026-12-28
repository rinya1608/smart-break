"use strict";

const SmartBreakMeeting = (() => {
    const leaveName = /^(?:(?:покинуть|завершить)(?: текущ(?:ую|ий))? (?:встречу|звонок|конференцию|разговор|комнату)|выйти из (?:встречи|звонка|конференции|комнаты)|отключиться(?: от (?:звонка|встречи|конференции))?|положить трубку|leave(?: the)? (?:call|meeting|conference|room)|end(?: the)? (?:call|meeting)|hang ?up)$/iu;
    const joinName = /^(?:присоединиться(?: к (?:встрече|звонку|конференции))?|подключиться(?: к (?:встрече|звонку|конференции))?|войти во встречу|join(?: (?:the )?(?:call|meeting)| now)?)$/iu;
    const waitingText = /(?:ожидайте (?:подключения|разрешения|допуска)|жд[её]м (?:подключения|разрешения|модератора)|организатор (?:скоро )?(?:впустит|подключит) вас|разрешени[ея] модератора|waiting (?:for|to be admitted)|someone will let you in)/iu;
    const leaveIds = /^(?:call[-_])?(?:hangup|hang-up|leave-call|leave-meeting|end-call|disconnect)(?:[-_]button)?$/iu;

    function normalize(value) {
        return (value ?? "").trim().replace(/\s+/gu, " ").replace(/\s*\([^)]{1,35}\)\s*$/u, "");
    }

    function classify(controls, notices = []) {
        const isMeeting = controls.some(control => (
            control.names.some(name => leaveName.test(normalize(name))) ||
            control.identifiers.some(identifier => leaveIds.test(identifier))
        ));
        if (isMeeting) return "meeting";

        const isJoining = controls.some(control => (
            !control.disabled && control.names.some(name => joinName.test(normalize(name)))
        ));
        if (isJoining || notices.some(notice => waitingText.test(notice))) return "joining";
        return "idle";
    }

    function visible(element) {
        if (!element.getClientRects().length || element.closest('[aria-hidden="true"], [hidden]')) return false;
        const style = getComputedStyle(element);
        return style.visibility === "visible" && style.display !== "none";
    }

    function read(document) {
        const buttons = document.querySelectorAll('button, [role="button"], input[type="button"], input[type="submit"]');
        const controls = Array.from(buttons).filter(visible).map(button => {
            const labelIds = (button.getAttribute("aria-labelledby") ?? "").split(/\s+/u).filter(Boolean);
            return {
                names: [
                    button.getAttribute("aria-label"),
                    button.getAttribute("title"),
                    button.getAttribute("data-tooltip"),
                    button.getAttribute("value"),
                    ...labelIds.map(id => document.getElementById(id)?.textContent),
                    button.textContent
                ].filter(Boolean),
                identifiers: ["data-testid", "data-test", "data-qa"].map(name => button.getAttribute(name)).filter(Boolean),
                disabled: button.disabled || button.getAttribute("aria-disabled") === "true"
            };
        });
        const notices = Array.from(document.querySelectorAll('h1, h2, [role="status"], [role="alert"], [role="heading"]'))
            .filter(visible).map(element => element.textContent ?? "");
        return classify(controls, notices);
    }

    return { classify, read };
})();

if (typeof module !== "undefined") module.exports = SmartBreakMeeting;
