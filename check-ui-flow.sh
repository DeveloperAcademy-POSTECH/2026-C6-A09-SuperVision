#!/bin/bash
set -euo pipefail
exec bash "$(dirname "$0")/Scripts/check-ui-flow.sh" "$@"
