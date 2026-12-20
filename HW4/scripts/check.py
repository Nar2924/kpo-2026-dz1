#!/usr/bin/env python3
"""Run against the Docker Compose deployment. Uses fresh user ids."""
import base64
import concurrent.futures
import json
import os
from pathlib import Path
import subprocess
import time
import urllib.error
import urllib.request
import uuid

ROOT = Path(__file__).resolve().parents[1]
GATEWAY = "http://127.0.0.1:" + os.environ.get("VYSHMARKET_PORT", "8080")
RABBIT = "http://127.0.0.1:" + os.environ.get("VYSHMARKET_RABBIT_PORT", "15672")


def http(method, url, user=None, body=None, headers=None, expected=200):
    request_headers = dict(headers or {})
    if user is not None:
        request_headers["X-User-Id"] = str(user)
    data = None
    if body is not None:
        data = json.dumps(body).encode()
        request_headers["Content-Type"] = "application/json"

    request = urllib.request.Request(url, data=data, method=method, headers=request_headers)
    try:
        with urllib.request.urlopen(request, timeout=15) as response:
            status = response.status
            text = response.read().decode()
    except urllib.error.HTTPError as error:
        status = error.code
        text = error.read().decode()

    assert status == expected, f"{method} {url}: expected {expected}, got {status}: {text}"
    return json.loads(text) if text else None


def api(method, path, user, body=None, expected=200):
    return http(method, GATEWAY + path, user, body, expected=expected)


def wait_for(action, description, timeout=45):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        result = action()
        if result:
            return result
        time.sleep(0.25)
    raise AssertionError(f"Timeout: {description}")


def wait_for_order(user, order_id):
    def completed():
        order = api("GET", f"/orders/{order_id}", user)
        return order if order["status"] in ("Paid", "Failed") else None

    return wait_for(completed, f"order {order_id} did not complete")


def new_user():
    return uuid.uuid4().int % 10**15 + 10**15


def database(db, sql):
    return subprocess.check_output(
        ["docker", "compose", "exec", "-T", "postgres", "psql", "-U", "postgres",
         "-d", db, "-At", "-v", "ON_ERROR_STOP=1", "-c", sql],
        cwd=ROOT, text=True, timeout=15
    ).strip()


def publish(queue, event):
    credentials = base64.b64encode(b"market:market-local").decode()
    result = http(
        "POST", RABBIT + "/api/exchanges/%2F/amq.default/publish",
        body={
            "properties": {"delivery_mode": 2, "message_id": event["messageId"],
                           "content_type": "application/json"},
            "routing_key": queue,
            "payload": json.dumps(event),
            "payload_encoding": "string"
        },
        headers={"Authorization": "Basic " + credentials}
    )
    assert result["routed"], f"Could not publish to {queue}"


def main():
    orders_docs = http("GET", GATEWAY + "/docs/orders/openapi.json")
    payments_docs = http("GET", GATEWAY + "/docs/payments/openapi.json")
    assert set(orders_docs["paths"]) == {"/orders", "/orders/{orderId}"}
    assert set(payments_docs["paths"]) == {"/accounts", "/accounts/top-up", "/accounts/balance"}

    user, other = new_user(), new_user()
    assert api("POST", "/accounts", user, expected=201)["balance"] == 0
    api("POST", "/accounts", user, expected=409)
    api("GET", "/accounts/balance", other, expected=404)
    api("POST", "/accounts/top-up", user, {"amount": 0}, expected=400)
    api("POST", "/accounts/top-up", other, {"amount": 100}, expected=404)
    assert api("POST", "/accounts/top-up", user, {"amount": 100000})["balance"] == 100000

    with concurrent.futures.ThreadPoolExecutor(max_workers=8) as executor:
        list(executor.map(lambda _: api("POST", "/accounts/top-up", user, {"amount": 1000}), range(8)))
    assert api("GET", "/accounts/balance", user)["balance"] == 108000
    print("OK: account operations and concurrent top-ups")

    first = api("POST", "/orders", user, {"amount": 30000}, expected=201)
    assert first["status"] == "Pending"
    assert wait_for_order(user, first["orderId"])["status"] == "Paid"
    assert api("GET", "/accounts/balance", user)["balance"] == 78000
    api("GET", f"/orders/{first['orderId']}", other, expected=404)

    with concurrent.futures.ThreadPoolExecutor(max_workers=2) as executor:
        parallel_orders = list(executor.map(
            lambda _: api("POST", "/orders", user, {"amount": 60000}, expected=201), range(2)
        ))
    parallel_results = [wait_for_order(user, order["orderId"]) for order in parallel_orders]
    assert sorted(order["status"] for order in parallel_results) == ["Failed", "Paid"]
    rejected = next(order for order in parallel_results if order["status"] == "Failed")
    assert rejected["failureReason"] == "InsufficientFunds"
    assert api("GET", "/accounts/balance", user)["balance"] == 18000
    assert len(api("GET", "/orders", user)) == 3
    print("OK: payment, insufficient funds, ownership and concurrent orders")

    missing = api("POST", "/orders", other, {"amount": 100}, expected=201)
    assert wait_for_order(other, missing["orderId"])["failureReason"] == "AccountNotFound"
    print("OK: order for a user without an account")

    # Leave enough funds to expose an accidental second debit.
    api("POST", "/accounts/top-up", user, {"amount": 100000})
    original_event = json.loads(database("orders_db",
        f"SELECT payload FROM outbox WHERE queue='payment.requests' "
        f"AND (payload::jsonb->>'orderId')::bigint={int(first['orderId'])}"))
    publish("payment.requests", original_event)
    publish("payment.requests", original_event)
    repeated_order = {**original_event, "messageId": str(uuid.uuid4())}
    publish("payment.requests", repeated_order)

    # Seeing the new inbox id proves the extra event was processed, not just queued.
    wait_for(lambda: database("payments_db",
        f"SELECT count(*) FROM inbox WHERE message_id='{repeated_order['messageId']}'") == "1",
        "duplicate order message did not reach Inbox")
    assert database("payments_db",
        f"SELECT count(*) FROM payments WHERE order_id={int(first['orderId'])}") == "1"
    assert api("GET", "/accounts/balance", user)["balance"] == 118000
    assert api("GET", f"/orders/{first['orderId']}", user)["status"] == "Paid"
    print("OK: repeated message id and a different message id for the same order")

    print(f"All checks passed. Test user: {user}")


if __name__ == "__main__":
    main()
