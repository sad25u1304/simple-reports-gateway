"""Acceptance checks for the running Compose project (Python 3.11+)."""
import argparse
import base64
import datetime
import http.client
import json
import pathlib
import ssl
import subprocess
import tempfile
import time
import urllib.error
import urllib.request
import uuid

ROOT = pathlib.Path(__file__).resolve().parents[1]
BASE = "https://localhost:8443"
REPORT_ID = "c1785ff7-9e11-4417-a130-874ce103bdaa"
REPORT = "/api/reports/definitions/" + REPORT_ID
STUBS = {"forms": "Forms Backend", "query": "MetaQuery Backend", "workflows": "Workflow Backend",
         "classic-agents": "Classic Agents Backend", "llm-agents": "LLM Agents Backend"}


def compose(*args):
    return subprocess.run(["docker", "compose", *args], cwd=ROOT, check=True)


def require(ok, message):
    if not ok:
        raise AssertionError(message)


def call(method, path, status, data=None, headers=None):
    req = urllib.request.Request(BASE + path, data=data, method=method, headers=headers or {})
    try:
        response = urllib.request.urlopen(req, context=TLS, timeout=9)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        payload = response.read()
        require(response.status == status, f"{method} {path}: {response.status}, expected {status}: {payload[:300]!r}")
        return payload, response.headers


def get(path):
    return json.loads(call("GET", path, 200)[0])


def validate_gateway():
    require("Простые отчёты" in call("GET", "/", 200)[0].decode(), "portal")
    for route, name in STUBS.items():
        require(get("/api/" + route + "/health")["service"] == name, route)
    for route in ["bi", "reports"]:
        call("GET", "/api/" + route + "/health", 200)
    for path in ["/api", "/api/unknown/page"]:
        require(json.loads(call("GET", path, 404)[0])["error"] == "unknown_api_route", path)
    body = '{"тест": "неизменённое тело"}'.encode()
    for method, status in [("POST", 201), ("PUT", 409), ("PATCH", 422), ("DELETE", 503)]:
        path = "/api/forms/echo?tag=a%2Bb&tag=b&empty=&status=" + str(status)
        result = json.loads(call(method, path, status, body, {"Content-Type": "application/json"})[0])
        require(result["method"] == method and result["path"] == "/echo", "method or path")
        require(result["query"]["tag"] == ["a+b", "b"] and result["query"]["empty"] == [""], "query")
        require(base64.b64decode(result["bodyBase64"]) == body, "request body")
    allowed = "http://localhost:5173"
    headers = {"Origin": allowed, "Access-Control-Request-Method": "PATCH",
               "Access-Control-Request-Headers": "content-type"}
    _, cors = call("OPTIONS", "/api/forms/echo", 204, headers=headers)
    require(cors.get("Access-Control-Allow-Origin") == allowed, "preflight origin")
    require("PATCH" in cors.get("Access-Control-Allow-Methods", "") and
            "content-type" in cors.get("Access-Control-Allow-Headers", "").lower(), "preflight permissions")
    _, actual = call("GET", "/api/forms/health", 200, headers={"Origin": allowed})
    require(actual.get("Access-Control-Allow-Origin") == allowed, "actual origin")
    headers["Origin"] = "https://other.invalid"
    _, denied = call("OPTIONS", "/api/forms/echo", 403, headers=headers)
    require(not denied.get("Access-Control-Allow-Origin"), "unlisted origin")
    call("OPTIONS", "/api/missing/echo", 404, headers=headers)


def change_report():
    current = get(REPORT)
    require(sum(row["students"] for row in current["rows"]) == current["total"] == 159, "report totals")
    title = "Контингент · " + uuid.uuid4().hex[:8]
    edit = {"title": title, "author": "Приёмка", "expectedRevision": current["revision"]}
    body = json.dumps(edit).encode()
    headers = {"Content-Type": "application/json"}
    saved = json.loads(call("PUT", REPORT, 200, body, headers)[0])
    require(str(uuid.UUID(saved["eventId"])) == saved["eventId"], "event UUID")
    require(saved["revision"] == current["revision"] + 1 and saved["reportId"] == REPORT_ID, "saved version")
    reread = get(REPORT)
    require(reread["title"] == title and reread["lastEventId"] == saved["eventId"], "source persistence and event lookup")
    call("PUT", REPORT, 409, body, headers)
    return saved, title


def wait(fn, seconds=45):
    deadline = time.monotonic() + seconds
    while True:
        try:
            return fn()
        except (AssertionError, OSError, urllib.error.URLError, http.client.HTTPException):
            if time.monotonic() >= deadline:
                raise
            time.sleep(.5)


def verify_receipt(saved, title, timeout=45):
    receipt = wait(lambda: get("/api/bi/events/" + saved["eventId"]), seconds=timeout)
    require(receipt["eventId"] == saved["eventId"] and receipt["reportId"] == REPORT_ID, "event correlation")
    require(receipt["revision"] == saved["revision"] and receipt["result"] == "applied", "consumer result")
    def utc(value):
        result = datetime.datetime.fromisoformat(value.replace("Z", "+00:00"))
        require(result.utcoffset() == datetime.timedelta(0), "expected UTC")
        return result
    require(utc(receipt["changedAtUtc"]) == utc(saved["changedAtUtc"]), "change timestamp")
    utc(receipt["processedAtUtc"])
    projection = get("/api/bi/projections/" + REPORT_ID)
    require(projection["title"] == title and projection["revision"] == saved["revision"], "projection")
    print("OK  eventId =", saved["eventId"], "revision =", saved["revision"], "result =", receipt["result"])


def check_offline():
    try:
        compose("stop", "bi")
        def unavailable():
            payload = json.loads(call("GET", "/api/bi/health", 502)[0])
            require(payload["error"] == "backend_unavailable", "unavailable error")
        wait(unavailable)
        saved, title = change_report()
        compose("stop", "gateway")
        compose("start", "bi")
        # This query goes directly to BI inside its container while the gateway is stopped.
        internal = "http://127.0.0.1:8080/events/" + saved["eventId"]
        def received_internally():
            result = subprocess.run(["docker", "compose", "exec", "-T", "bi", "wget", "-qO-", internal],
                                    cwd=ROOT, capture_output=True, timeout=8)
            require(result.returncode == 0, "waiting for queued event without gateway")
            require(json.loads(result.stdout)["eventId"] == saved["eventId"], "internal receipt")
        wait(received_internally, seconds=75)
    finally:
        compose("start", "bi", "gateway")
    verify_receipt(saved, title)


def check_broker_recovery():
    # Keep both HTTP services running and exercise the persistent outbox.
    try:
        compose("stop", "rabbitmq")
        saved, title = change_report()
        call("GET", "/api/bi/events/" + saved["eventId"], 404)
    finally:
        compose("start", "rabbitmq")
    verify_receipt(saved, title, timeout=120)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--outage", action="store_true", help="exercise BI, gateway and broker outages, restarting each afterwards")
    args = parser.parse_args()
    with tempfile.TemporaryDirectory() as tmp:
        cert = str(pathlib.Path(tmp) / "localhost.crt")
        compose("cp", "gateway:/etc/nginx/tls/localhost.crt", cert)
        TLS = ssl.create_default_context(cafile=cert)
        wait(validate_gateway)
        print("OK  HTTPS, 7 routes, forwarding, CORS, 404")
        verify_receipt(*change_report())
        if args.outage:
            check_offline()
            check_broker_recovery()
