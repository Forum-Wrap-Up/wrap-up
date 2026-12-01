const assert = require("node:assert/strict");
const { readFileSync } = require("node:fs");
const path = require("node:path");
const { test } = require("node:test");
const vm = require("node:vm");

const scriptPath = path.join(__dirname, "..", "src", "ForumWrapUp.Web", "wwwroot", "js", "local-time.js");
const script = readFileSync(scriptPath, "utf8");

function renderTime(dateTime) {
    const container = { hidden: true };
    const time = { dateTime, textContent: "", hidden: true, closest: () => container };
    const document = {
        documentElement: { lang: "it" },
        querySelectorAll: () => [time]
    };

    vm.runInNewContext(script, { document, Intl });
    return { time, container };
}

for (const [zone, timestamp, expected] of [
    ["Europe/Rome", "2026-12-01T15:00:00.0000000Z", "01/12/2026, 16:00"],
    ["Europe/Rome", "2026-07-01T15:00:00.0000000Z", "01/07/2026, 17:00"],
    ["Europe/Rome", "2026-03-29T00:30:00Z", "29/03/2026, 01:30"],
    ["Europe/Rome", "2026-03-29T01:30:00Z", "29/03/2026, 03:30"],
    ["America/New_York", "2026-12-01T01:00:00Z", "30/11/2026, 20:00"],
    ["Asia/Tokyo", "2026-12-01T23:30:00Z", "02/12/2026, 08:30"]
]) {
    test(`formats ${timestamp} in the user's ${zone} time zone`, (context) => {
        const previousZone = process.env.TZ;
        context.after(() => {
            if (previousZone === undefined)
                delete process.env.TZ;
            else
                process.env.TZ = previousZone;
        });
        process.env.TZ = zone;

        const { time, container } = renderTime(timestamp);

        assert.equal(time.textContent, expected);
        assert.equal(time.hidden, false);
        assert.equal(container.hidden, false);
        assert.equal(time.dateTime, timestamp);
    });
}

test("keeps an invalid timestamp hidden instead of displaying a misleading date", () => {
    const { time, container } = renderTime("invalid");

    assert.equal(time.textContent, "");
    assert.equal(time.hidden, true);
    assert.equal(container.hidden, true);
});

test("runs on pages without any timestamps", () => {
    const document = {
        documentElement: { lang: "it" },
        querySelectorAll: () => []
    };

    assert.doesNotThrow(() => vm.runInNewContext(script, { document, Intl }));
});
