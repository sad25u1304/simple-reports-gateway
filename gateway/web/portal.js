"use strict";
const byId = id => document.getElementById(id);
const definition = "/api/reports/definitions/c1785ff7-9e11-4417-a130-874ce103bdaa";
let revision = 0;
let lastEvent = null;

async function request(path, options = {}) {
    const response = await fetch(path, { ...options, cache: "no-store", signal: AbortSignal.timeout(8000) });
    const data = await response.json().catch(() => ({}));
    if (!response.ok) {
        const error = new Error(data.error || "HTTP " + response.status);
        error.status = response.status;
        throw error;
    }
    return data;
}

async function loadReport() {
    const report = await request(definition);
    showDefinition(report);
    byId("total").textContent = report.total;
    byId("rows").replaceChildren(...report.rows.map(row => {
        const tr = document.createElement("tr");
        tr.insertCell().textContent = row.department;
        const count = tr.insertCell();
        count.className = "num";
        count.textContent = row.students;
        return tr;
    }));
    if (report.lastEventId) trackReceipt(report.lastEventId);
}

function showDefinition(report) {
    revision = report.revision;
    byId("heading").textContent = report.title;
    byId("meta").textContent = report.author + " · Редакция " + report.revision;
    byId("title").value = report.title;
    byId("author").value = report.author;
}

function trackReceipt(eventId) {
    lastEvent = eventId;
    byId("eid").textContent = eventId;
    byId("receipt").hidden = false;
    byId("result").textContent = "Ожидание";
    byId("time").textContent = "—";
    byId("status").textContent = "Изменения сохранены. Ожидается подтверждение от BI…";
    void checkReceipt(eventId);
}

async function checkReceipt(eventId) {
    byId("retry").hidden = true;
    const deadline = Date.now() + 12000;
    while (Date.now() < deadline && lastEvent === eventId) {
        try {
            const receipt = await request("/api/bi/events/" + eventId);
            if (lastEvent !== eventId) return;
            byId("result").textContent = receipt.result;
            byId("time").textContent = new Date(receipt.processedAtUtc).toISOString();
            byId("status").textContent = "BI обработал редакцию " + receipt.revision + ".";
            return;
        } catch (error) {
            if (![404, 502, 503].includes(error.status)) break;
            await new Promise(resolve => setTimeout(resolve, 600));
        }
    }
    if (lastEvent !== eventId) return;
    byId("status").textContent = "Отчёт сохранён. Подтверждение от BI пока не получено.";
    byId("retry").hidden = false;
}

byId("retry").onclick = () => checkReceipt(lastEvent);
byId("editor").onsubmit = async event => {
    event.preventDefault();
    byId("save").disabled = true;
    byId("edit-status").textContent = "";
    const edit = { title: byId("title").value.trim(), author: byId("author").value.trim(), expectedRevision: revision };
    try {
        const saved = await request(definition, {
            method: "PUT", headers: { "Content-Type": "application/json" }, body: JSON.stringify(edit)
        });
        showDefinition({ ...edit, revision: saved.revision });
        trackReceipt(saved.eventId);
    } catch (error) {
        const messages = {no_changes: "Заголовок и автор совпадают с сохранённой версией.",
            revision_conflict: "Отчёт изменился в другой вкладке. Обновите страницу.",
            invalid_definition: "Укажите непустые заголовок и имя автора."};
        byId("edit-status").textContent = messages[error.message] || "Не удалось подтвердить сохранение. Обновите страницу для проверки.";
    } finally { byId("save").disabled = false; }
};
loadReport().then(() => { byId("save").disabled = false; }).catch(() => {
    byId("heading").textContent = "Отчёт недоступен";
    byId("status").textContent = "Проверьте состояние Reports Backend и обновите страницу.";
});
