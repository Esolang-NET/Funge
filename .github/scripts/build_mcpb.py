#!/usr/bin/env python3
"""Build the per-RID .mcpb (MCP Bundle) release assets for dotnet-funge-mcp.

Inputs are the standalone Native AOT executables already extracted from the
RID tool packages by the release workflow (dotnet-funge-mcp-<tag>-<rid>[.exe]
in --executables-dir). The AOT executable is self-contained: the RID packages
carry fingerprint .pdb/.xml files and Esolang.Generator.Abstractions.dll next
to it, but none of those are read by the AOT binary (all fingerprint code is
linked in), and the portable 'any' package's DLLs belong to the non-AOT build,
so each bundle ships the executable alone under server/.

The host-RID (linux-x64) executable is probed once for the initialize and
tools/list results; tool definitions are platform-independent, so the same
static responses are embedded in every RID's manifest. Each manifest is
validated and packed with the pinned mcpb CLI (--mcpb). Packing uses
--no-discover because dynamic tool discovery would try to run the win-x64 /
osx-* binaries on the Linux publish runner; the tools list comes from the
host-RID probe instead, and the packed linux-x64 bundle is unpacked and
smoke-tested against the embedded static responses before this script
succeeds.

Usage:
  build_mcpb.py --tag v4.1.2 --executables-dir artifacts/executables \
      --output-dir artifacts/mcpb --staging-dir artifacts/mcpb-staging \
      --icon icon.png --license LICENSE --mcpb path/to/mcpb
"""

import argparse
import json
import os
import re
import shutil
import struct
import subprocess
import sys
import zlib
import zipfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import mcp_probe  # noqa: E402

# RID -> (mcpb compatibility platform, executable suffix)
RIDS = {
    "win-x64": ("win32", ".exe"),
    "linux-x64": ("linux", ""),
    "osx-x64": ("darwin", ""),
    "osx-arm64": ("darwin", ""),
}
HOST_RID = "linux-x64"
ICON_SIZE = 512

DESCRIPTION = (
    "Run and debug Funge-98 programs via the funge_run, funge_step, "
    "funge_fingerprints, and funge_state MCP tools. On platforms "
    "without a bundle, run the same server with `dnx dotnet-funge-mcp` "
    "instead."
)
FALLBACK_NOTE = (
    "This bundle contains a Native AOT build for one platform. On any other "
    "platform (or architecture), run the same MCP server via NuGet instead: "
    "`dnx dotnet-funge-mcp` (requires the .NET SDK), which selects the "
    "matching Native AOT package or falls back to the portable build."
)


def asset_tag(tag):
    # Mirror the release workflow: asset names cannot contain '/', and gh
    # parses '#' in a file argument as a display-label separator.
    return tag.replace("/", "-").replace("#", "-")


def version_of(tag):
    # Tags are v-prefixed (the release workflow triggers on v*), matching
    # inject_mcpb_packages.py, which derives the tag as v<server.json
    # version>. Build metadata (+) is rejected: GitHub sanitizes it in
    # asset names, which would break the expected asset names/URLs.
    if not tag.startswith("v"):
        raise SystemExit(f"error: tag {tag!r} does not start with 'v'")
    version = tag[1:]
    if not re.fullmatch(
        r"[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?", version
    ):
        raise SystemExit(f"error: cannot derive a version from tag {tag!r}")
    return version


# --- PNG icon resize (stdlib only; the publish runner has no Pillow) ---


def _paeth(a, b, c):
    p = a + b - c
    pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
    if pa <= pb and pa <= pc:
        return a
    if pb <= pc:
        return b
    return c


def decode_png(data):
    """Decode an 8-bit non-interlaced gray/RGB/gray+alpha/RGBA PNG.

    Returns (width, height, channels, rows) with rows as lists of bytearray
    scanlines without filter bytes, or None for anything else.
    """
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        return None
    pos = 8
    width = height = bit_depth = color_type = interlace = None
    idat = bytearray()
    try:
        while pos < len(data):
            (length,) = struct.unpack(">I", data[pos : pos + 4])
            chunk_type = data[pos + 4 : pos + 8]
            chunk = data[pos + 8 : pos + 8 + length]
            if len(chunk) != length:
                return None
            pos += 12 + length
            if chunk_type == b"IHDR":
                width, height, bit_depth, color_type, _, _, interlace = (
                    struct.unpack(">IIBBBBB", chunk)
                )
            elif chunk_type == b"tRNS":
                # Transparency this decoder would silently drop; let the
                # caller bundle the original icon instead.
                return None
            elif chunk_type == b"IDAT":
                idat += chunk
            elif chunk_type == b"IEND":
                break
    except struct.error:
        return None
    channels = {0: 1, 2: 3, 4: 2, 6: 4}.get(color_type)
    if (
        channels is None
        or bit_depth != 8
        or interlace != 0
        or not width
        or not height
    ):
        return None
    try:
        raw = zlib.decompress(bytes(idat))
    except zlib.error:
        return None
    stride = width * channels
    if len(raw) != height * (stride + 1):
        return None
    rows = []
    previous = bytearray(stride)
    offset = 0
    for _ in range(height):
        filter_type = raw[offset]
        offset += 1
        row = bytearray(raw[offset : offset + stride])
        offset += stride
        for i in range(stride):
            left = row[i - channels] if i >= channels else 0
            up = previous[i]
            up_left = previous[i - channels] if i >= channels else 0
            if filter_type == 1:
                row[i] = (row[i] + left) & 0xFF
            elif filter_type == 2:
                row[i] = (row[i] + up) & 0xFF
            elif filter_type == 3:
                row[i] = (row[i] + (left + up) // 2) & 0xFF
            elif filter_type == 4:
                row[i] = (row[i] + _paeth(left, up, up_left)) & 0xFF
            elif filter_type != 0:
                return None
        rows.append(row)
        previous = row
    return width, height, channels, rows


def encode_png(width, height, channels, rows):
    color_type = {1: 0, 3: 2, 2: 4, 4: 6}[channels]
    raw = b"".join(b"\x00" + bytes(row) for row in rows)

    def chunk(chunk_type, payload):
        return (
            struct.pack(">I", len(payload))
            + chunk_type
            + payload
            + struct.pack(">I", zlib.crc32(chunk_type + payload) & 0xFFFFFFFF)
        )

    return (
        b"\x89PNG\r\n\x1a\n"
        + chunk(
            b"IHDR",
            struct.pack(">IIBBBBB", width, height, 8, color_type, 0, 0, 0),
        )
        + chunk(b"IDAT", zlib.compress(raw, 9))
        + chunk(b"IEND", b"")
    )


def resized_icon(source_path, destination_path, size=ICON_SIZE):
    """Write a size x size copy of the icon; return the actual (w, h) written.

    Box-average downscale (the repo icon is 650x650 RGBA). If the source is
    not a PNG this script can decode, the original is copied unchanged and
    mcpb validate will warn about the size, exactly as it did for the
    prototype; the release is not blocked over a cosmetic icon.
    """
    with open(source_path, "rb") as handle:
        data = handle.read()
    decoded = decode_png(data)
    if decoded is None:
        print(
            f"warning: {source_path} is not an 8-bit non-interlaced PNG this "
            "script can resize; bundling it unchanged",
            file=sys.stderr,
        )
        with open(destination_path, "wb") as handle:
            handle.write(data)
        return None
    width, height, channels, rows = decoded
    if width == size and height == size:
        with open(destination_path, "wb") as handle:
            handle.write(data)
        return width, height

    out_rows = []
    for out_y in range(size):
        y0 = out_y * height // size
        y1 = max(y0 + 1, (out_y + 1) * height // size)
        out_row = bytearray(size * channels)
        for out_x in range(size):
            x0 = out_x * width // size
            x1 = max(x0 + 1, (out_x + 1) * width // size)
            count = (x1 - x0) * (y1 - y0)
            # Alpha-premultiplied averaging for gray+alpha / RGBA, so
            # transparent pixels do not fringe the visible edges with
            # their (invisible) color values.
            has_alpha = channels in (2, 4)
            alpha_total = 0
            if has_alpha:
                for y in range(y0, y1):
                    row = rows[y]
                    for x in range(x0, x1):
                        alpha_total += row[x * channels + channels - 1]
            for channel in range(channels):
                total = 0
                for y in range(y0, y1):
                    row = rows[y]
                    for x in range(x0, x1):
                        value = row[x * channels + channel]
                        if has_alpha and channel < channels - 1:
                            value *= row[x * channels + channels - 1]
                        total += value
                if has_alpha and channel < channels - 1:
                    averaged = (
                        (total + alpha_total // 2) // alpha_total
                        if alpha_total
                        else 0
                    )
                else:
                    averaged = (total + count // 2) // count
                out_row[out_x * channels + channel] = averaged
        out_rows.append(out_row)
    with open(destination_path, "wb") as handle:
        handle.write(encode_png(size, size, channels, out_rows))
    return size, size


# --- Manifest ---


def build_manifest(rid, version, static_responses):
    platform, suffix = RIDS[rid]
    entry_point = f"server/dotnet-funge-mcp{suffix}"
    initialize = static_responses["initialize"]
    listed_tools = static_responses["tools/list"].get("tools") or []
    if not listed_tools:
        raise SystemExit("error: tools/list returned no tools")
    tools = [
        {"name": tool["name"], "description": tool.get("description", "")}
        for tool in listed_tools
    ]
    instructions = initialize.get("instructions", "")
    long_description = (
        (instructions + "\n\n" if instructions else "") + FALLBACK_NOTE
    )
    return {
        "$schema": "https://raw.githubusercontent.com/modelcontextprotocol/mcpb/main/dist/mcpb-manifest-v0.3.schema.json",
        "manifest_version": "0.3",
        "name": "dotnet-funge-mcp",
        "display_name": "Funge-98 (Esolang-NET)",
        "version": version,
        "description": DESCRIPTION,
        "long_description": long_description,
        "author": {"name": "Esolang-NET", "url": "https://github.com/Esolang-NET"},
        "repository": {
            "type": "git",
            "url": "https://github.com/Esolang-NET/Funge.git",
        },
        "homepage": "https://github.com/Esolang-NET/Funge",
        "documentation": "https://github.com/Esolang-NET/Funge/blob/main/Interpreter.Mcp/README.md",
        "support": "https://github.com/Esolang-NET/Funge/issues",
        "icon": "icon.png",
        "icons": [{"src": "icon.png", "size": f"{ICON_SIZE}x{ICON_SIZE}"}],
        "server": {
            "type": "binary",
            "entry_point": entry_point,
            "mcp_config": {
                "command": "${__dirname}/" + entry_point,
                "args": [],
                "env": {},
            },
        },
        "tools": tools,
        "tools_generated": False,
        "keywords": ["funge", "funge-98", "befunge", "esolang", "mcp", "dotnet"],
        "license": "MIT",
        "compatibility": {"platforms": [platform]},
        "_meta": {
            "com.microsoft.windows": {"static_responses": static_responses},
        },
    }


def fix_executable_bit(bundle, entry_point):
    """Set the executable bit on the server entry inside the packed bundle.

    mcpb.cli 0.3.5 packs every file as mode 100644 even when the staged
    executable is 0755 (verified locally), which would leave the linux /
    darwin bundles non-executable after a host unpacks them. The bundle is a
    plain zip, so rewrite it with the entry point at 100755 and every other
    entry byte-identical.
    """
    rewritten = bundle + ".tmp"
    found = False
    with zipfile.ZipFile(bundle) as source, zipfile.ZipFile(
        rewritten, "w", zipfile.ZIP_DEFLATED
    ) as destination:
        destination.comment = source.comment
        for info in source.infolist():
            data = source.read(info.filename)
            new_info = zipfile.ZipInfo(info.filename, info.date_time)
            new_info.compress_type = info.compress_type
            new_info.create_system = info.create_system
            new_info.external_attr = info.external_attr
            new_info.internal_attr = info.internal_attr
            new_info.extra = info.extra
            new_info.comment = info.comment
            if info.filename == entry_point:
                found = True
                new_info.create_system = 3  # unix, so external_attr modes apply
                new_info.external_attr = 0o100755 << 16
            destination.writestr(new_info, data)
    if not found:
        os.remove(rewritten)
        raise SystemExit(f"error: {bundle} has no entry point {entry_point!r}")
    os.replace(rewritten, bundle)


def run_mcpb(mcpb, arguments):
    env = dict(os.environ)
    # mcpb.cli targets net8.0; the publish job installs only .NET 10/11, so
    # allow rolling forward to the installed major version.
    env["DOTNET_ROLL_FORWARD"] = "LatestMajor"
    print("+", mcpb, *arguments)
    completed = subprocess.run([mcpb, *arguments], env=env)
    if completed.returncode != 0:
        raise SystemExit(
            f"error: mcpb {' '.join(arguments)} failed with {completed.returncode}"
        )


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--tag", required=True)
    parser.add_argument("--executables-dir", required=True)
    parser.add_argument("--output-dir", required=True)
    parser.add_argument("--staging-dir", required=True)
    parser.add_argument("--icon", required=True)
    parser.add_argument("--license", required=True)
    parser.add_argument("--mcpb", required=True, help="path to the mcpb CLI")
    args = parser.parse_args(argv)

    version = version_of(args.tag)
    tag = asset_tag(args.tag)

    executables = {}
    for rid, (_, suffix) in RIDS.items():
        path = os.path.join(
            args.executables_dir, f"dotnet-funge-mcp-{tag}-{rid}{suffix}"
        )
        if not os.path.isfile(path) or os.path.getsize(path) == 0:
            raise SystemExit(f"error: standalone executable not found: {path}")
        executables[rid] = path

    host_executable = os.path.abspath(executables[HOST_RID])
    if not os.access(host_executable, os.X_OK):
        os.chmod(host_executable, 0o755)
    static_responses = mcp_probe.capture(host_executable)
    server_info = static_responses["initialize"].get("serverInfo", {})
    if server_info.get("name") != "dotnet-funge-mcp":
        raise SystemExit(
            f"error: serverInfo.name is {server_info.get('name')!r}, "
            "expected 'dotnet-funge-mcp'"
        )
    if server_info.get("version") != version:
        raise SystemExit(
            f"error: serverInfo.version is {server_info.get('version')!r} but "
            f"tag {args.tag!r} implies {version!r}; bump the version to match "
            "the tag before releasing"
        )

    os.makedirs(args.output_dir, exist_ok=True)
    os.makedirs(args.staging_dir, exist_ok=True)
    icon_path = os.path.join(args.staging_dir, "icon.png")
    icon_dimensions = resized_icon(args.icon, icon_path)

    bundles = []
    for rid, (platform, suffix) in RIDS.items():
        stage = os.path.join(args.staging_dir, rid)
        if os.path.isdir(stage):
            shutil.rmtree(stage)
        os.makedirs(os.path.join(stage, "server"))
        bundled_executable = os.path.join(
            stage, "server", f"dotnet-funge-mcp{suffix}"
        )
        shutil.copyfile(executables[rid], bundled_executable)
        if suffix == "":
            os.chmod(bundled_executable, 0o755)
        shutil.copyfile(icon_path, os.path.join(stage, "icon.png"))
        shutil.copyfile(args.license, os.path.join(stage, "LICENSE"))

        manifest = build_manifest(rid, version, static_responses)
        if icon_dimensions is None:
            # Icon was copied unresized; do not claim a size we did not make.
            del manifest["icons"]
        manifest_path = os.path.join(stage, "manifest.json")
        with open(manifest_path, "w", encoding="utf-8") as handle:
            json.dump(manifest, handle, indent=2, ensure_ascii=False)
            handle.write("\n")

        run_mcpb(args.mcpb, ["validate", manifest_path])
        bundle = os.path.join(
            args.output_dir, f"dotnet-funge-mcp-{tag}-{rid}.mcpb"
        )
        if os.path.exists(bundle):
            os.remove(bundle)
        run_mcpb(args.mcpb, ["pack", "--no-discover", stage, bundle])
        if not os.path.isfile(bundle) or os.path.getsize(bundle) == 0:
            raise SystemExit(f"error: mcpb pack produced no bundle: {bundle}")
        if suffix == "":
            fix_executable_bit(bundle, f"server/dotnet-funge-mcp{suffix}")
        bundles.append(bundle)

    if len(bundles) != len(RIDS):
        raise SystemExit(
            f"error: expected {len(RIDS)} .mcpb bundles, built {len(bundles)}"
        )

    # Every bundle must contain exactly the staged files, and the
    # executable inside a unix bundle must keep its executable bit, or the
    # host cannot launch it after unpacking.
    for rid, (_, suffix) in RIDS.items():
        bundle = os.path.join(
            args.output_dir, f"dotnet-funge-mcp-{tag}-{rid}.mcpb"
        )
        entry_point = f"server/dotnet-funge-mcp{suffix}"
        with zipfile.ZipFile(bundle) as archive:
            names = set(archive.namelist())
            expected = {"manifest.json", "icon.png", "LICENSE", entry_point}
            if names != expected:
                raise SystemExit(
                    f"error: {bundle} contains {sorted(names)}, "
                    f"expected {sorted(expected)}"
                )
            if suffix == "":
                info = archive.getinfo(entry_point)
                mode = info.external_attr >> 16
                if not mode & 0o111:
                    raise SystemExit(
                        f"error: {bundle} stores {entry_point} without "
                        f"an executable bit (mode {mode:o})"
                    )

    # Smoke-test the packed host-RID bundle exactly as a host would unpack
    # it, comparing live responses with the embedded static responses.
    smoke_dir = os.path.join(args.staging_dir, "smoke")
    if os.path.isdir(smoke_dir):
        shutil.rmtree(smoke_dir)
    os.makedirs(smoke_dir)
    host_bundle = os.path.join(
        args.output_dir, f"dotnet-funge-mcp-{tag}-{HOST_RID}.mcpb"
    )
    with zipfile.ZipFile(host_bundle) as archive:
        archive.extractall(smoke_dir)
    smoke_executable = os.path.join(smoke_dir, "server", "dotnet-funge-mcp")
    os.chmod(smoke_executable, 0o755)
    mcp_probe.smoke(
        os.path.abspath(smoke_executable),
        os.path.join(smoke_dir, "manifest.json"),
    )

    for bundle in bundles:
        print(f"built {bundle} ({os.path.getsize(bundle)} bytes)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
