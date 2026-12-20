#!/usr/bin/env bash
# Uso (Git Bash, con el editor cerrado): tools/unity.sh preparar | probar | web
cd "$(dirname "$0")/.." || exit 1
U="${UNITY:-/c/Program Files/Unity/Hub/Editor/6000.7.1f1/Editor/Unity.com}"
P="$(cygpath -w "$PWD/unity/MythRivals")"; L="artifacts/unity/$1.log"; mkdir -p artifacts/unity
case "$1" in
  preparar) "$U" -batchmode -quit -projectPath "$P" -executeMethod MythRivals.EditorTools.ProjectTools.Setup -logFile "$L" ;;
  web) "$U" -batchmode -quit -projectPath "$P" -buildTarget WebGL -executeMethod MythRivals.EditorTools.ProjectTools.BuildWeb -logFile "$L" ;;
  probar) "$U" -batchmode -projectPath "$P" -runTests -testPlatform PlayMode -testResults "$(cygpath -w "$PWD/artifacts/unity/pruebas.xml")" -logFile "$L" ;;
  *) echo "preparar | probar | web"; exit 2 ;;
esac
r=$?
grep -nE "error CS|^[A-Za-z.]+Exception:|Aborting|Versión web|Build failed" "$L" | cut -c1-260 | sort -u -t: -k2 | head -20
echo "$1: código $r"; exit $r
