#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP_DIR="${HOME}/.local/share/unigate"
BIN_DIR="${HOME}/.local/bin"
ICON_DIR="${HOME}/.local/share/icons/hicolor/256x256/apps"
DESKTOP_DIR="${HOME}/.local/share/applications"

if ! python3 -c "import tkinter" 2>/dev/null; then
  echo "Error: python3-tk is required. Install it first (e.g. sudo apt install python3-tk)."
  exit 1
fi

mkdir -p "$APP_DIR/assets" "$BIN_DIR" "$ICON_DIR" "$DESKTOP_DIR"
cp "$SCRIPT_DIR/unigate.py" "$APP_DIR/unigate.py"
if [ -f "$SCRIPT_DIR/assets/unigate.png" ]; then
  cp "$SCRIPT_DIR/assets/unigate.png" "$APP_DIR/assets/unigate.png"
  cp "$SCRIPT_DIR/assets/unigate.png" "$ICON_DIR/unigate.png"
fi

cat > "$BIN_DIR/unigate" <<EOF
#!/usr/bin/env bash
exec python3 "$APP_DIR/unigate.py" "\$@"
EOF
chmod +x "$BIN_DIR/unigate"

cp "$SCRIPT_DIR/unigate.desktop" "$DESKTOP_DIR/unigate.desktop"
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "$DESKTOP_DIR" || true

echo "UniGate installed! Run 'unigate' (make sure ~/.local/bin is in your PATH) or launch it from your app menu."
