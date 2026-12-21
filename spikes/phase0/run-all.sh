#!/usr/bin/env bash
# Phase 0 local spikes. Talks only to 127.0.0.1:2222.
set -uo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
SPIKE="$ROOT/spikes/phase0"
OUT="${NCURITY_PHASE0_OUT:-/tmp/ncurity-phase0/out}"
export PATH="${HOME}/.dotnet:${PATH}"
export DOTNET_ROOT="${HOME}/.dotnet"
export NCURITY_PHASE0_PASSWORD="${NCURITY_PHASE0_PASSWORD:-Phase0LocalOnly!}"
export NCURITY_PHASE0_KEY="${NCURITY_PHASE0_KEY:-/tmp/ncurity-phase0/client/id_ed25519}"
export NCURITY_PHASE0_WORK="${NCURITY_PHASE0_WORK:-/tmp/ncurity-phase0/work}"
export NCURITY_PHASE0_OUT="$OUT"

mkdir -p "$OUT" "$NCURITY_PHASE0_WORK"

{
  echo "timestamp_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo "host=$(hostname)"
  echo "uname=$(uname -a)"
  echo "dotnet=$(dotnet --version)"
  echo "python=$(python3 --version)"
  echo "paramiko=$(python3 -c 'import paramiko; print(paramiko.__version__)')"
  echo "target=127.0.0.1:2222 user=ncuritytest"
  echo "note=local test server only; no customer or production host"
} | tee "$OUT/environment.txt"

python3 - <<'PY'
import socket, sys
s = socket.socket(); s.settimeout(2)
try:
    s.connect(("127.0.0.1", 2222))
except Exception as e:
    print("local sshd is not listening on 127.0.0.1:2222:", e, file=sys.stderr)
    sys.exit(2)
finally:
    s.close()
print("local sshd reachable on 127.0.0.1:2222")
PY

echo "=== OpenSSH local smoke ===" | tee "$OUT/openssh-smoke.txt"
ssh -o StrictHostKeyChecking=accept-new -o UserKnownHostsFile=/tmp/ncurity-phase0/known/known_hosts \
  -i "$NCURITY_PHASE0_KEY" -o IdentitiesOnly=yes -p 2222 ncuritytest@127.0.0.1 \
  'echo OPENSSH_LOCAL_OK; whoami' | tee -a "$OUT/openssh-smoke.txt"

echo "=== SSH.NET ==="
dotnet run --project "$SPIKE/sshnet/SshNetSpike.csproj" -c Release -- "$OUT" | tee "$OUT/sshnet.stdout.txt"
echo "sshnet_exit=${PIPESTATUS[0]}" | tee -a "$OUT/sshnet.stdout.txt"

echo "=== Tmds.Ssh ==="
dotnet run --project "$SPIKE/tmds/TmdsSpike.csproj" -c Release -- "$OUT" | tee "$OUT/tmds.stdout.txt"
echo "tmds_exit=${PIPESTATUS[0]}" | tee -a "$OUT/tmds.stdout.txt"

echo "=== Paramiko reference ==="
python3 "$SPIKE/paramiko_reuse.py" "$OUT" | tee "$OUT/paramiko.stdout.txt"
echo "paramiko_exit=${PIPESTATUS[0]}" | tee -a "$OUT/paramiko.stdout.txt"

echo "=== Highlight ==="
dotnet run --project "$SPIKE/highlight/HighlightSpike.csproj" -c Release -- "$OUT" | tee "$OUT/highlight.stdout.txt"
echo "highlight_exit=${PIPESTATUS[0]}" | tee -a "$OUT/highlight.stdout.txt"

echo "=== Parser ==="
dotnet run --project "$SPIKE/parser/ParserSpike.csproj" -c Release -- "$OUT" | tee "$OUT/parser.stdout.txt"
echo "parser_exit=${PIPESTATUS[0]}" | tee -a "$OUT/parser.stdout.txt"

echo "=== Xshell originals ===" | tee "$OUT/xshell-files.txt"
for f in \
  "references/xshell/Ejes.hls" \
  "references/xshell/New Highlight Set (Sample).hls" \
  "references/xshell/SJSONG_Black 1.scs" \
  "references/xshell/White on Black.scs" \
  "references/xshell/XTerm.scs"
do
  if [[ -f "$ROOT/$f" ]]; then
    echo "PRESENT $f" | tee -a "$OUT/xshell-files.txt"
  else
    echo "MISSING $f" | tee -a "$OUT/xshell-files.txt"
  fi
done

echo "done"
