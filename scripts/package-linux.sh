#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
label=${1:-dev}
[[ "$label" =~ ^(dev|[0-9]{8}|v?[0-9]+\.[0-9]+\.[0-9]+)$ ]] || exit 2
name='Screen to Prompt'
stage=$(mktemp -d)
trap 'rm -rf -- "$stage"' EXIT
bundle="$stage/$name"
mkdir -p "$bundle/docs/screenshots" dist/linux dist/packages
dotnet publish src/linux/ScreenToPrompt.Linux.csproj -c Release --no-restore -warnaserror -o "$bundle/app"
install -m 644 LICENSE README.md "$bundle/"
install -m 644 docs/screenshots/{setup,linux-setup,wayland-setup}.png "$bundle/docs/screenshots/"
install -m 644 /usr/share/common-licenses/LGPL-2 "$bundle/app/GtkSharp-LICENSE.txt"
install -m 644 src/linux/NOTICES.txt "$bundle/app/"
cat > "$bundle/$name" <<'LAUNCHER'
#!/bin/sh
set -eu
base=$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)
exec "$base/app/ScreenToPrompt" "$@"
LAUNCHER
chmod 755 "$bundle/$name" "$bundle/app/ScreenToPrompt"
# Only the compiler's portable runtime and the explicitly selected documentation belong here.
python3 - "$bundle" <<'PY'
import json, pathlib, shutil, sys
root = pathlib.Path(sys.argv[1])
app = root / "app"
assets = json.loads(pathlib.Path("src/linux/obj/project.assets.json").read_text(encoding="utf-8-sig"))
version = next(p.split("/")[1] for p in json.loads((app/"ScreenToPrompt.deps.json").read_text())["libraries"]
               if p.lower().startswith("runtimepack.microsoft.netcore.app.runtime.linux-x64/"))
runtime = pathlib.Path(assets["project"]["restore"]["packagesPath"]) / "microsoft.netcore.app.runtime.linux-x64" / version
for notice in ["LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT"]:
    shutil.copyfile(runtime / notice, app / ("dotnet-" + notice))
for path in root.rglob("*"):
    if path.is_symlink():
        raise SystemExit("Unexpected symlink in package")
    if path.is_file() and path.parent == app:
        if path.name not in ("ScreenToPrompt", "createdump", "LICENSE", "portal.py", "browser.py", "ScreenToPrompt.deps.json", "ScreenToPrompt.runtimeconfig.json") and path.suffix.lower() not in (".dll", ".so", ".txt"):
            raise SystemExit(f"Unexpected supporting file {path.name}")
PY
zip="dist/packages/$name-Linux-$label.tar.gz"
find "$bundle" -type d -exec chmod 755 {} +
find "$bundle/app" -type f -exec chmod 644 {} +
chmod 755 "$bundle/app/ScreenToPrompt" "$bundle/app/createdump"
tar -C "$stage" --owner=0 --group=0 --numeric-owner -czf "$stage/package.tar.gz" "$name"
mkdir "$stage/check"
tar -xzf "$stage/package.tar.gz" -C "$stage/check"
diff -qr "$bundle" "$stage/check/$name"
display_tests="$PWD/scripts/test-linux-displays.sh"
portal_tests="$PWD/tests/linux/portal_test.py"
browser_tests="$PWD/tests/linux/browser_test.py"
(
    cd "$stage/check/$name"
    test -x "./$name"
    test -x app/ScreenToPrompt
    cmp LICENSE app/LICENSE
    test -s app/GtkSharp.dll
    test -s app/portal.py
    env -u DISPLAY -u WAYLAND_DISPLAY HOME="$stage" /usr/bin/python3 -I -B "$browser_tests" "$PWD/app/browser.py"
    env -u DISPLAY -u WAYLAND_DISPLAY HOME="$stage" /usr/bin/python3 -I "$portal_tests" "$PWD/app/portal.py"
    test -s app/dotnet-LICENSE.TXT
    test -s docs/screenshots/linux-setup.png
    test -s docs/screenshots/wayland-setup.png
    test -s docs/screenshots/setup.png
    bash "$display_tests" "./$name" --smoke
)
cp -a "$bundle" dist/linux/
cp "$stage/package.tar.gz" "$zip"
sha256sum "$zip"
