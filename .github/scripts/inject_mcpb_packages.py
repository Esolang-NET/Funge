#!/usr/bin/env python3
"""Inject .mcpb packages from the GitHub Release into a server.json copy.

The repository's Interpreter.Mcp/.mcp/server.json stays NuGet-only: the
.mcpb entries carry the release asset URL and its SHA-256, which only exist
after the release workflow has uploaded the bundles, so committing them
would go stale every version. publish-mcp.yml runs this after the NuGet
packages are promoted, producing the submission copy that is validated and
published to the MCP Registry:

  {"registryType": "mcpb",
   "identifier": "https://github.com/Esolang-NET/Funge/releases/download/v<version>/dotnet-funge-mcp-v<version>-<rid>.mcpb",
   "fileSha256": "<64 lowercase hex>",
   "version": "<version>",
   "transport": {"type": "stdio"}}

(field shape per the Registry server schema 2025-12-11, which server.json
already references). The NuGet package entry is kept as-is. Missing or
unexpected .mcpb assets fail loudly instead of publishing a partial set.

Usage:
  inject_mcpb_packages.py --server-json Interpreter.Mcp/.mcp/server.json \
      --output server-submission.json --repository Esolang-NET/Funge
  # --release-json <file> reads a saved `gh api .../releases/tags/<tag>`
  # response instead of calling gh (for local testing).
"""

import argparse
import hashlib
import json
import os
import re
import subprocess
import sys
import urllib.request

RIDS = ["win-x64", "linux-x64", "osx-x64", "osx-arm64"]


def fetch_release(repository, tag, release_json_path):
    if release_json_path:
        with open(release_json_path, encoding="utf-8") as handle:
            return json.load(handle)
    completed = subprocess.run(
        ["gh", "api", f"repos/{repository}/releases/tags/{tag}"],
        capture_output=True,
        text=True,
    )
    if completed.returncode != 0:
        raise SystemExit(
            f"error: gh api for release {tag} in {repository} failed:\n"
            f"{completed.stderr.strip()}\n"
            "The release workflow must have created the GitHub Release with "
            "the .mcpb assets before publishing to the MCP Registry."
        )
    return json.loads(completed.stdout)


def sha256_of_url(url, expected_size):
    digest = hashlib.sha256()
    total = 0
    request = urllib.request.Request(
        url, headers={"User-Agent": "inject_mcpb_packages"}
    )
    with urllib.request.urlopen(request, timeout=60) as response:
        while True:
            chunk = response.read(1024 * 1024)
            if not chunk:
                break
            total += len(chunk)
            digest.update(chunk)
    # A truncated stream must not silently produce a wrong fileSha256.
    if total != expected_size or total == 0:
        raise SystemExit(
            f"error: downloaded {total} bytes from {url}, "
            f"expected {expected_size}"
        )
    return digest.hexdigest()


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--server-json", required=True)
    parser.add_argument("--output", required=True)
    parser.add_argument(
        "--repository",
        default=os.environ.get("GITHUB_REPOSITORY", "Esolang-NET/Funge"),
    )
    parser.add_argument("--release-json")
    args = parser.parse_args(argv)

    with open(args.server_json, encoding="utf-8") as handle:
        server = json.load(handle)
    version = server.get("version")
    if not version or not re.fullmatch(
        r"[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?", version
    ):
        raise SystemExit(f"error: server.json version is not usable: {version!r}")
    tag = f"v{version}"

    release = fetch_release(args.repository, tag, args.release_json)
    if release.get("tag_name") != tag:
        raise SystemExit(
            f"error: release tag is {release.get('tag_name')!r}, expected {tag!r}"
        )
    assets = {asset["name"]: asset for asset in release.get("assets", [])}

    expected = {f"dotnet-funge-mcp-{tag}-{rid}.mcpb": rid for rid in RIDS}
    present_mcpb = {name for name in assets if name.endswith(".mcpb")}
    missing = sorted(set(expected) - present_mcpb)
    unexpected = sorted(present_mcpb - set(expected))
    if missing or unexpected:
        details = []
        if missing:
            details.append(f"missing .mcpb assets: {', '.join(missing)}")
        if unexpected:
            details.append(f"unexpected .mcpb assets: {', '.join(unexpected)}")
        raise SystemExit(
            f"error: GitHub Release {tag} does not carry exactly the expected "
            f".mcpb bundles ({'; '.join(details)}). Refusing to publish a "
            "partial or mismatched package set to the MCP Registry."
        )

    packages = []
    for rid in RIDS:
        name = f"dotnet-funge-mcp-{tag}-{rid}.mcpb"
        url = assets[name].get("browser_download_url", "")
        expected_url = (
            f"https://github.com/{args.repository}/releases/download/{tag}/{name}"
        )
        if url != expected_url:
            raise SystemExit(
                f"error: asset {name} download URL is {url!r}, "
                f"expected {expected_url!r}"
            )
        asset = assets[name]
        if asset.get("state") not in (None, "uploaded"):
            raise SystemExit(
                f"error: asset {name} state is {asset.get('state')!r}, "
                "expected 'uploaded'"
            )
        print(f"hashing {url}")
        file_sha256 = sha256_of_url(url, asset.get("size"))
        if not re.fullmatch(r"[0-9a-f]{64}", file_sha256):
            raise SystemExit(f"error: bad SHA-256 for {name}: {file_sha256!r}")
        # Cross-check GitHub's own asset digest when the API provides one.
        github_digest = asset.get("digest")
        if github_digest and github_digest != f"sha256:{file_sha256}":
            raise SystemExit(
                f"error: SHA-256 mismatch for {name}: downloaded "
                f"{file_sha256}, GitHub reports {github_digest}"
            )
        packages.append(
            {
                "registryType": "mcpb",
                "identifier": url,
                "fileSha256": file_sha256,
                "version": version,
                "transport": {"type": "stdio"},
            }
        )

    existing = server.get("packages", [])
    if any(package.get("registryType") == "mcpb" for package in existing):
        raise SystemExit(
            "error: server.json already contains mcpb packages; the repository "
            "copy must stay NuGet-only so hashes are never committed stale"
        )
    server["packages"] = existing + packages

    with open(args.output, "w", encoding="utf-8") as handle:
        json.dump(server, handle, indent=2, ensure_ascii=False)
        handle.write("\n")
    print(
        f"wrote {args.output} with {len(existing)} existing + "
        f"{len(packages)} mcpb packages for {tag}"
    )
    return 0


if __name__ == "__main__":
    sys.exit(main())
