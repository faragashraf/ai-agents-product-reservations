import concurrent.futures
import http.cookiejar
import json
import os
from pathlib import Path
import socket
import sqlite3
import subprocess
import tempfile
import time
import urllib.error
import urllib.request
import uuid


ROOT = Path(__file__).resolve().parents[1]
API = ROOT / "app/Reservations.Api"
WEB = ROOT / "app/Reservations.Web/dist/reservations/browser"
DLL = API / "bin/Release/net10.0/Reservations.Api.dll"


def client():
    return urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))


def request(client, base, path, value=None):
    data = json.dumps(value).encode() if value is not None else None
    headers = {"Content-Type": "application/json"} if data is not None else {}
    message = urllib.request.Request(base + path, data=data, headers=headers)
    try:
        with client.open(message, timeout=8) as response:
            content = response.read()
            if response.headers.get_content_type() == "text/html":
                return response.status, content.decode()
            return response.status, json.loads(content) if content else None
    except urllib.error.HTTPError as error:
        content = error.read()
        return error.code, json.loads(content) if content else None


def check_api(base, path):
    guest, nada, omar, operator = (client() for _ in range(4))

    status, html = request(guest, base, "/")
    assert status == 200 and "<app-root>" in html, (status, "missing Angular app")

    status, first = request(guest, base, "/api/products?limit=1")
    assert status == 200 and first["items"][0]["available"] == 1 and first["nextAfter"] == 1
    status, second = request(guest, base, "/api/products?limit=1&after=1")
    assert status == 200 and second["items"][0]["id"] == 2
    assert request(guest, base, "/api/products?limit=99")[0] == 400

    def reserve(who, product, attempt):
        return request(who, base, "/api/reservations", {"productId": product, "attemptId": str(attempt)})

    assert reserve(guest, 1, uuid.uuid4())[0] == 401
    for who, key, role in [(nada, "student-a", "customer"), (omar, "student-b", "customer"),
                           (operator, "operator", "operator")]:
        status, session = request(who, base, "/api/demo/session", {"profile": key})
        assert status == 200 and session["role"] == role

    assert reserve(nada, 1, uuid.UUID(int=0))[0] == 400
    assert reserve(nada, 999, uuid.uuid4())[0] == 404
    assert reserve(operator, 2, uuid.uuid4())[0] == 403
    stale_status, stale_body = request(omar, base, "/api/reservations", {
        "productId": 2, "attemptId": str(uuid.uuid4()), "expectedSubject": "student-a",
    })
    assert stale_status == 409 and stale_body["title"] == "session_changed"

    contender_keys = [uuid.uuid4(), uuid.uuid4()]
    with concurrent.futures.ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda args: reserve(args[0], 1, args[1]),
                                [(nada, contender_keys[0]), (omar, contender_keys[1])]))
    assert sorted(result[0] for result in results) == [201, 409], results
    winner_index = next(index for index, result in enumerate(results) if result[0] == 201)
    winning, other = [(nada, omar), (omar, nada)][winner_index]
    record = results[winner_index][1]
    key = contender_keys[winner_index]
    booking = "/api/reservations/" + str(record["id"])
    assert reserve(winning, 1, key) == (200, record)
    mismatch_status, mismatch = reserve(winning, 2, key)
    assert mismatch_status == 409 and mismatch["title"] == "attempt_product_mismatch"
    assert request(winning, base, booking) == (200, record)
    assert request(other, base, booking)[0] == 404
    assert request(nada, base, "/api/operations/reservations/count")[0] == 403
    assert request(operator, base, "/api/operations/reservations/count") == (200, {"count": 1})

    with sqlite3.connect(path) as database:
        stock = database.execute("SELECT Available FROM Products WHERE Id = 1").fetchone()
        rows = database.execute("SELECT Id, ProductId FROM Reservations").fetchall()
    assert stock == (0,) and rows == [(record["id"], 1)]

    return {
        "status": "passed",
        "firstPage": first,
        "concurrentResponseCodes": [result[0] for result in results],
        "createdReservation": record,
        "remainingStock": stock[0],
        "rowCount": len(rows),
        "covered": ["Angular shell", "pagination", "invalid request", "authentication", "roles",
                    "ownership", "stale browser session", "last unit under concurrency", "idempotent replay", "SQLite persistence"],
    }


def main():
    assert DLL.is_file(), "Build Reservations.Api in Release configuration before running this test."
    assert (WEB / "index.html").is_file(), "Build Reservations.Web before running this test."
    with tempfile.TemporaryDirectory(prefix="course-reservations-") as folder:
        path = Path(folder) / "verify.sqlite3"
        with socket.socket() as probe:
            probe.bind(("127.0.0.1", 0))
            port = probe.getsockname()[1]
        base = f"http://127.0.0.1:{port}"
        env = {
            **os.environ,
            "ASPNETCORE_ENVIRONMENT": "Development",
            "ASPNETCORE_URLS": base,
            "Course__EnableDemoProfiles": "true",
            "Course__Database": str(path),
            "Course__WebRoot": str(WEB),
        }
        with (Path(folder) / "server.log").open("w+") as log:
            process = subprocess.Popen(["dotnet", str(DLL)], cwd=API, env=env, stdout=log, stderr=log)
            try:
                for _ in range(80):
                    try:
                        if request(client(), base, "/health")[0] == 200:
                            break
                    except (OSError, urllib.error.URLError, ValueError):
                        if process.poll() is not None:
                            log.seek(0)
                            raise RuntimeError(log.read())
                        time.sleep(.125)
                else:
                    raise RuntimeError("The local test API did not become ready")
                print(json.dumps(check_api(base, path), ensure_ascii=False, indent=2))
            finally:
                process.terminate()
                try:
                    process.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.wait()


if __name__ == "__main__":
    main()
