#!/usr/bin/env bash
# QuarkAsset v2 一键打包（Linux / macOS 代理机）
# 用法：UNITY_PATH=/path/to/Unity TARGET=Android VERSION=1.0.5 ./Tools/quark-build.sh
set -euo pipefail

PROJECT_PATH="${PROJECT_PATH:-$(cd "$(dirname "$0")/.." && pwd)}"
LOG_FILE="${LOG_FILE:-$PROJECT_PATH/quark-build.log}"
REPORT_PATH="${REPORT_PATH:-}"

if [[ -z "${UNITY_PATH:-}" ]]; then
  echo "UNITY_PATH 未设置" >&2
  exit 1
fi
if [[ ! -x "$UNITY_PATH" ]]; then
  echo "Unity 可执行文件不可用：$UNITY_PATH" >&2
  exit 1
fi

ARGS=(
  -batchmode
  -nographics
  -quit
  -projectPath "$PROJECT_PATH"
  -executeMethod Quark.Editor.V2.QuarkAssetCI.Build
  -logFile "$LOG_FILE"
)
[[ -n "${TARGET:-}" ]] && ARGS+=(-quarkTarget "$TARGET")
[[ -n "${VERSION:-}" ]] && ARGS+=(-quarkVersion "$VERSION")
[[ -n "${INTERNAL_VERSION:-}" ]] && ARGS+=(-quarkInternalVersion "$INTERNAL_VERSION")
[[ -n "${REMOTE_URL:-}" ]] && ARGS+=(-quarkRemoteUrl "$REMOTE_URL")
[[ -n "${REMOTE_BUILD_PATH:-}" ]] && ARGS+=(-quarkRemoteBuildPath "$REMOTE_BUILD_PATH")
[[ -n "${COMPRESSION:-}" ]] && ARGS+=(-quarkCompression "$COMPRESSION")
[[ -n "${CLEAN:-}" ]] && ARGS+=(-quarkClean "$CLEAN")
[[ -n "${SETTINGS:-}" ]] && ARGS+=(-quarkSettings "$SETTINGS")
[[ -n "$REPORT_PATH" ]] && ARGS+=(-quarkReportPath "$REPORT_PATH")

set +e
"$UNITY_PATH" "${ARGS[@]}"
EXIT_CODE=$?
set -e

echo "Unity exit code: $EXIT_CODE"
grep -E '\[QuarkCI\]|QUARK_BUILD_(SUCCESS|FAILED)' "$LOG_FILE" || true

if [[ $EXIT_CODE -ne 0 ]]; then
  exit $EXIT_CODE
fi
if ! grep -q 'QUARK_BUILD_SUCCESS' "$LOG_FILE"; then
  echo "Unity 返回 0，但日志中没有 QUARK_BUILD_SUCCESS" >&2
  exit 3
fi
echo "QuarkAsset v2 build succeeded."
