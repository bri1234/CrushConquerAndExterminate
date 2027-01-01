#!/bin/sh

set -e

cd "$(dirname "$0")"

dotnet clean CrushConquerAndExterminate.slnx
dotnet build CrushConquerAndExterminate.slnx
