#!/usr/bin/env bash
# Verify that a directory holds exactly the two RID-less pointer tool
# packages (dotnet-funge / dotnet-funge-mcp) and nothing else, and
# that they really are pointers: tools/any/any/DotnetToolSettings.xml
# listing every RID package, including the portable 'any' fallback.
# The MCP pointer must also keep PackageType McpServer and
# .mcp/server.json, which MCP Registry validation reads from the
# RID-less package.
#
# Usage: verify-pointer-packages.sh <package-dir>
set -euo pipefail

dir="${1:?usage: verify-pointer-packages.sh <package-dir>}"
shopt -s nullglob

all=("$dir"/*)
if [ "${#all[@]}" -ne 2 ]; then
  echo "::error::expected exactly the two pointer packages in ${dir}, found ${#all[@]} files: ${all[*]}" >&2
  exit 1
fi

for tool in dotnet-funge dotnet-funge-mcp; do
  pkgs=("$dir"/${tool}.[0-9]*.nupkg)
  if [ "${#pkgs[@]}" -ne 1 ]; then
    echo "::error::expected exactly one pointer package for ${tool} in ${dir}, found ${#pkgs[@]}" >&2
    exit 1
  fi
  if ! settings="$(unzip -p "${pkgs[0]}" tools/any/any/DotnetToolSettings.xml)"; then
    echo "::error::${pkgs[0]} has no tools/any/any/DotnetToolSettings.xml; it is not a pointer package" >&2
    exit 1
  fi
  for rid in win-x64 linux-x64 osx-x64 osx-arm64 any; do
    if ! grep -q "RuntimeIdentifier=\"${rid}\" Id=\"${tool}.${rid}\"" <<<"$settings"; then
      echo "::error::${pkgs[0]} does not point to ${tool}.${rid}; DotnetToolSettings.xml:" >&2
      echo "$settings" >&2
      exit 1
    fi
  done
done

mcp_pkgs=("$dir"/dotnet-funge-mcp.[0-9]*.nupkg)
if ! unzip -Z1 "${mcp_pkgs[0]}" | grep -xF '.mcp/server.json' >/dev/null; then
  echo "::error::${mcp_pkgs[0]} does not contain .mcp/server.json" >&2
  exit 1
fi
if ! unzip -p "${mcp_pkgs[0]}" dotnet-funge-mcp.nuspec | grep -E '<packageType[^>]*name="McpServer"' >/dev/null; then
  echo "::error::${mcp_pkgs[0]} nuspec does not declare PackageType McpServer" >&2
  exit 1
fi

echo "Pointer packages in ${dir} verified."
