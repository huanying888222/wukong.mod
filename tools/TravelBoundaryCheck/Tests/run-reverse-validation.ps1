$ErrorActionPreference = 'Stop'
& python -X utf8 (Join-Path $PSScriptRoot 'reverse.py')
exit $LASTEXITCODE
