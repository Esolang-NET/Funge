#!/usr/bin/env python3
"""Probe a stdio MCP server executable: initialize + tools/list (+ smoke call).

Used by the release workflow to capture the static responses embedded in the
.mcpb manifests, to smoke-test the unpacked linux-x64 bundle against those
static responses, and by native-aot-ci to smoke-test the win-x64 executable
(which the Linux publish job cannot run).

Usage:
  mcp_probe.py capture <executable>            # print {"initialize": ..., "tools/list": ...}
  mcp_probe.py smoke <executable> [--manifest <manifest.json>]

`smoke` additionally calls funge_run (Hello World) and funge_fingerprints
(BOOL) so a bundle that starts but cannot execute still fails, and, when a
manifest is given, checks that its
_meta.com.microsoft.windows.static_responses match the live results exactly.
"""

import argparse
import json
import queue
import subprocess
import sys
import threading

PROTOCOL_VERSION = "2025-06-18"
TIMEOUT_SECONDS = 60

HELLO_WORLD_SOURCE = '64+"!dlroW olleH">:#,_@'


def probe(executable, *, smoke_call=False):
    """Run the server once over stdio and return {method: result} by request id."""
    requests = [
        {
            "jsonrpc": "2.0",
            "id": 1,
            "method": "initialize",
            "params": {
                "protocolVersion": PROTOCOL_VERSION,
                "capabilities": {},
                "clientInfo": {"name": "mcp_probe", "version": "1.0.0"},
            },
        },
        {"jsonrpc": "2.0", "method": "notifications/initialized"},
        {"jsonrpc": "2.0", "id": 2, "method": "tools/list", "params": {}},
    ]
    if smoke_call:
        requests.append(
            {
                "jsonrpc": "2.0",
                "id": 3,
                "method": "tools/call",
                "params": {
                    "name": "funge_run",
                    "arguments": {
                        "source": HELLO_WORLD_SOURCE,
                        "fingerprints": ["BOOL"],
                    },
                },
            }
        )
        requests.append(
            {
                "jsonrpc": "2.0",
                "id": 4,
                "method": "tools/call",
                "params": {
                    "name": "funge_fingerprints",
                    "arguments": {"name": "BOOL"},
                },
            }
        )

    # Interactive request/response, not one bulk write followed by EOF: the
    # stdio transport treats EOF as shutdown and may drop queued requests
    # before answering them, so each request waits for its response.
    process = subprocess.Popen(
        [executable],
        stdin=subprocess.PIPE,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        text=True,
    )
    lines = queue.Queue()

    def read_stdout():
        for line in process.stdout:
            lines.put(line)
        lines.put(None)

    threading.Thread(target=read_stdout, daemon=True).start()

    results = {}
    try:
        for request in requests:
            process.stdin.write(json.dumps(request) + "\n")
            process.stdin.flush()
            if "id" not in request:
                continue
            while True:
                try:
                    line = lines.get(timeout=TIMEOUT_SECONDS)
                except queue.Empty:
                    raise SystemExit(
                        f"error: {executable} did not answer request id "
                        f"{request['id']} ({request['method']}) within "
                        f"{TIMEOUT_SECONDS}s"
                    )
                if line is None:
                    raise SystemExit(
                        f"error: {executable} closed stdout before answering "
                        f"request id {request['id']} ({request['method']}); "
                        f"stderr:\n{process.stderr.read()}"
                    )
                message = json.loads(line)
                if message.get("id") != request["id"]:
                    continue  # server notification; not a response
                if "error" in message:
                    raise SystemExit(
                        f"error: {request['method']} returned a JSON-RPC error: "
                        f"{json.dumps(message['error'])}"
                    )
                results[request["id"]] = message["result"]
                break
    finally:
        if process.stdin and not process.stdin.closed:
            process.stdin.close()
        try:
            returncode = process.wait(timeout=TIMEOUT_SECONDS)
        except subprocess.TimeoutExpired:
            process.kill()
            raise SystemExit(
                f"error: {executable} did not exit within {TIMEOUT_SECONDS}s "
                "after stdin closed"
            )
    if returncode != 0:
        raise SystemExit(
            f"error: {executable} exited with {returncode}\n"
            f"stderr:\n{process.stderr.read()}"
        )
    return results


def capture(executable):
    results = probe(executable)
    return {"initialize": results[1], "tools/list": results[2]}


def smoke(executable, manifest_path=None):
    results = probe(executable, smoke_call=True)

    run = results[3].get("structuredContent") or {}
    if run.get("status") != "completed" or run.get("outputText") != "Hello World!\n":
        raise SystemExit(
            f"error: funge_run smoke call did not complete with Hello World: "
            f"{json.dumps(results[3])}"
        )
    fingerprints = results[4].get("structuredContent") or {}
    listed = fingerprints.get("fingerprints") or []
    if fingerprints.get("status") != "completed" or [f.get("name") for f in listed] != [
        "BOOL"
    ]:
        raise SystemExit(
            f"error: funge_fingerprints smoke call failed: {json.dumps(results[4])}"
        )

    if manifest_path is not None:
        with open(manifest_path, encoding="utf-8") as handle:
            manifest = json.load(handle)
        static = (
            manifest.get("_meta", {})
            .get("com.microsoft.windows", {})
            .get("static_responses", {})
        )
        for method, request_id in (("initialize", 1), ("tools/list", 2)):
            if static.get(method) != results[request_id]:
                raise SystemExit(
                    f"error: manifest static_responses[{method!r}] does not match "
                    f"the live {method} result from {executable}"
                )
        server_info = results[1].get("serverInfo", {})
        if manifest.get("name") != server_info.get("name") or manifest.get(
            "version"
        ) != server_info.get("version"):
            raise SystemExit(
                "error: manifest name/version "
                f"({manifest.get('name')!r}/{manifest.get('version')!r}) do not match "
                f"serverInfo ({server_info.get('name')!r}/{server_info.get('version')!r})"
            )

    tools = [tool["name"] for tool in results[2].get("tools", [])]
    print(f"smoke OK: {executable} tools={tools}")


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    subparsers = parser.add_subparsers(dest="command", required=True)

    capture_parser = subparsers.add_parser("capture")
    capture_parser.add_argument("executable")

    smoke_parser = subparsers.add_parser("smoke")
    smoke_parser.add_argument("executable")
    smoke_parser.add_argument("--manifest")

    args = parser.parse_args(argv)
    if args.command == "capture":
        print(json.dumps(capture(args.executable), indent=2))
    else:
        smoke(args.executable, args.manifest)
    return 0


if __name__ == "__main__":
    sys.exit(main())
