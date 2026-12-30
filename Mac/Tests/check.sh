#!/bin/bash
set -euo pipefail
python3 -m venv "$RUNNER_TEMP/venv"
"$RUNNER_TEMP/venv/bin/pip" install --quiet pillow
"$RUNNER_TEMP/venv/bin/python" tests/make_fixtures.py "$RUNNER_TEMP/fixtures"
swiftc -swift-version 5 -whole-module-optimization Mac/Library.swift Mac/Location.swift Mac/QQ.swift Mac/Recognition.swift Mac/Tests/main.swift -o "$RUNNER_TEMP/check"
"$RUNNER_TEMP/check" "$RUNNER_TEMP/fixtures"
