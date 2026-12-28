const assert = require("node:assert/strict");
const { spawn } = require("node:child_process");
const { randomUUID } = require("node:crypto");
const { mkdtempSync, realpathSync, rmSync } = require("node:fs");
const { tmpdir } = require("node:os");
const { basename, dirname, resolve, join } = require("node:path");
const { setTimeout: delay } = require("node:timers/promises");
const { test } = require("node:test");

const executable = resolve(process.argv[2] ?? "dist/SmartBreak/app/SmartBreak.exe");
const origin = "chrome-extension://aeggmjbdikahlafjkpcojdfehbmgeicc/";

function frame(message) {
    const body = Buffer.from(JSON.stringify(message));
    const header = Buffer.alloc(4);
    header.writeUInt32LE(body.length);
    return Buffer.concat([header, body]);
}

test("the published Windows app accepts a meeting over native messaging", { timeout: 30_000 }, async () => {
    const tempRoot = realpathSync(tmpdir());
    const scratch = mkdtempSync(join(tempRoot, "smartbreak-smoke-"));
    const options = {
        env: { ...process.env, DOTNET_BUNDLE_EXTRACT_BASE_DIR: scratch },
        windowsHide: true
    };
    const app = spawn(executable, [], options);
    app.on("error", () => {});
    const host = spawn(executable, [origin], options);
    host.on("error", () => {});
    host.stdin.on("error", () => {});
    const closed = child => new Promise(resolve => child.once("close", resolve));
    const done = Promise.all([closed(host), closed(app)]);
    let output = Buffer.alloc(0);
    let appErrors = "";
    let hostErrors = "";
    app.stderr.on("data", chunk => { appErrors += chunk; });
    host.stderr.on("data", chunk => { hostErrors += chunk; });
    host.stdout.on("data", chunk => { output = Buffer.concat([output, chunk]); });

    async function report(message) {
        host.stdin.write(frame(message));
        for (let attempt = 0; attempt < 120; attempt++) {
            if (output.length >= 4 && output.length >= output.readUInt32LE(0) + 4) {
                const end = output.readUInt32LE(0) + 4;
                const reply = JSON.parse(output.subarray(4, end));
                output = output.subarray(end);
                return reply.connected;
            }
            assert.equal(host.exitCode, null, "the native host stays alive");
            await delay(50);
        }
        assert.fail("the native host did not reply");
    }

    try {
        await delay(350);
        assert.equal(app.exitCode, null, `the tray process started: ${appErrors}`);
        const source = randomUUID();
        let accepted = false;
        for (let attempt = 0; attempt < 5 && !accepted; attempt++) {
            accepted = await report({ source, state: "meeting" });
            if (!accepted) await delay(250);
        }
        assert.equal(accepted, true, `the tray process acknowledged the meeting: ${appErrors} ${hostErrors}`);
        assert.equal(app.exitCode, null, "the tray process stays alive");
        assert.equal(await report({ source, state: "idle" }), true, "the meeting can end");
        assert.equal(await report({ source, state: "invalid" }), false, "unexpected states are rejected");
    } finally {
        host.stdin.end();
        host.kill();
        app.kill();
        await done;
        const extracted = realpathSync(scratch);
        if (dirname(extracted) === tempRoot && basename(extracted).startsWith("smartbreak-smoke-")) {
            rmSync(extracted, { recursive: true, force: true });
        }
    }
});
