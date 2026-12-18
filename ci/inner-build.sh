#!/usr/bin/env bash
set -uo pipefail
LC=/opt/unity/Editor/Data/Resources/Licensing/Client/Unity.Licensing.Client
PROJECT=/project/ExportedProject
if "$LC" --help 2>&1 | grep -q -- '--include-personal'; then
  FLAGS="--activate-all --include-personal"
else
  FLAGS="--activate-all"
fi
echo "=== ACTIVATE ($FLAGS)"
ACT=$(mktemp)
for i in 1 2 3; do
  "$LC" $FLAGS --username "$UNITY_EMAIL" --password "$UNITY_PASSWORD" 2>&1 | tee "$ACT"
  if grep -qE 'Activation processed successfully|Serial number assigned to|ASSIGN_SEAT' "$ACT"; then break; fi
  echo "=== activation attempt $i retry"
  sleep 20
done
if ! grep -qE 'Activation processed successfully|Serial number assigned to|ASSIGN_SEAT' "$ACT"; then
  echo "=== ACTIVATION FAILED"; cat "$ACT"; exit 3
fi
echo "=== ACTIVATION OK"
echo "=== BUILD"
RC=1
for attempt in 1 2 3 4 5; do
  BLOG=$(mktemp)
  unity-editor -nographics -quit -batchmode -accept-apiupdate -logFile /dev/stdout \
    -projectPath "$PROJECT" -buildTarget Android -executeMethod HussBuild.PerformBuild 2>&1 | tee "$BLOG"
  RC=${PIPESTATUS[0]}
  echo "=== BUILD ATTEMPT $attempt EXIT $RC"
  if [ "$RC" -eq 0 ]; then break; fi
  if grep -qE 'status code 429|Too Many Requests|Could not GET|Could not resolve all files|Connect timed out|Read timed out|Could not download' "$BLOG"; then
    echo "=== MAVEN RATE LIMIT/NETWORK ERROR, retry $attempt in 30s"
    sleep 30
    continue
  fi
  break
done
echo "=== BUILD EXIT $RC"
echo "=== RETURN LICENSE"
RET=$(mktemp)
"$LC" --return-ulf 2>&1 | tee "$RET" || true
if grep -q 'Ulf license file not found' "$RET"; then
  unity-editor -nographics -quit -batchmode -logFile /dev/stdout -returnlicense \
    -username "$UNITY_EMAIL" -password "$UNITY_PASSWORD" -projectPath "$PROJECT" 2>&1 | tail -30 || true
fi
echo "=== OUTPUT"
ls -la "$PROJECT/build/Android" 2>/dev/null || echo "no build output"
exit $RC
