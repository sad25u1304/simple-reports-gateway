const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const web = path.join(__dirname, "../gateway/web");
const html = fs.readFileSync(path.join(web, "index.html"), "utf8");
const script = fs.readFileSync(path.join(web, "portal.js"), "utf8");
const tick = () => new Promise(resolve => setImmediate(resolve));
const reply = data => ({ok: true, json: async () => data});
const report = {revision: 2, title: "Набор", author: "Учебный отдел", rows: [], total: 0};
const receipt = revision => reply({result: "applied", revision, processedAtUtc: "2026-01-15T10:00:00Z"});

function openPortal(fetch) {
    const elements = new Map(Array.from(html.matchAll(/id="([^"]+)"/g), match => {
        return [match[1], {replaceChildren() {}}];
    }));
    const document = {getElementById: id => elements.get(id)};
    vm.runInNewContext(script, {document, fetch, AbortSignal, setTimeout});
    return id => elements.get(id);
}

test("reopening the report retrieves its receipt from BI", async () => {
    const calls = [];
    const el = openPortal(async url => {
        calls.push(url);
        return url.startsWith("/api/reports/") ? reply({...report, lastEventId: "latest"}) : receipt(2);
    });
    await tick();
    assert.equal(calls[1], "/api/bi/events/latest");
    assert.equal(el("eid").textContent, "latest");
    assert.equal(el("result").textContent, "applied");
});

test("slow acknowledgement cannot overwrite the next edit or block the form", async () => {
    let finishOld;
    const pending = new Promise(resolve => { finishOld = resolve; });
    const el = openPortal(async (url, options) => {
        if (url === "/api/bi/events/old") return pending;
        if (url === "/api/bi/events/new") return receipt(3);
        if (options.method === "PUT") {
            assert.equal(JSON.parse(options.body).expectedRevision, 2);
            return reply({eventId: "new", revision: 3});
        }
        return reply({...report, lastEventId: "old"});
    });
    await tick();
    assert.equal(el("save").disabled, false);
    el("title").value = "Новый набор";
    await el("editor").onsubmit({preventDefault() {}});
    await tick();
    finishOld(receipt(2));
    await tick();
    assert.equal(el("eid").textContent, "new");
    assert.equal(el("status").textContent, "BI обработал редакцию 3.");
    assert.equal(el("heading").textContent, "Новый набор");
});
