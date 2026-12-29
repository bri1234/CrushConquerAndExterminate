#!/bin/sh

set -eu

dotnet test CrushConquerAndExterminate.slnx --filter "Category!=LongRunning" "$@"
