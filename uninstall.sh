#!/bin/bash
# cxbooks Uninstaller
# Removes cxbooks binary
# Copyright (c) Nikolaos Protopapas. All rights reserved.
# Licensed under the MIT License.

INSTALL_DIR="$HOME/.local/bin"

echo "cxbooks Uninstaller"
echo ""

# Remove binary
if [ -f "$INSTALL_DIR/cxbooks" ]; then
    rm "$INSTALL_DIR/cxbooks"
    echo "✓ Removed $INSTALL_DIR/cxbooks"
else
    echo "  Binary not found at $INSTALL_DIR/cxbooks"
fi

# Remove uninstaller
if [ -f "$INSTALL_DIR/cxbooks-uninstall.sh" ]; then
    rm "$INSTALL_DIR/cxbooks-uninstall.sh"
fi

# Clean PATH from shell config: THE LINE install.sh WROTE, AND ONLY THAT ONE. Matched whole and as fixed text, so a
# line of the user's own that also names ~/.local/bin (pipx adds one) is kept. Rewritten through a temp file with
# POSIX grep, not `sed -i`; `cat >` keeps the file's own permissions, and a link stays a link.
# NOTE: other cx apps install to the same directory and write the same line, so removing it can take
# them off PATH as well. Only do it when nothing else is left in the directory.
LINE="export PATH=\"$INSTALL_DIR:\$PATH\""
if [ -d "$INSTALL_DIR" ] && [ -n "$(ls -A "$INSTALL_DIR" 2>/dev/null)" ]; then
    echo ""
    echo "  Kept the PATH entry for $INSTALL_DIR (other programs are still installed there)."
else
    for RC in "$HOME/.bashrc" "$HOME/.zshrc"; do
        if [ -f "$RC" ] && grep -qxF "$LINE" "$RC" 2>/dev/null; then
            TMP=$(mktemp) || continue
            grep -vxF "$LINE" "$RC" > "$TMP"
            cat "$TMP" > "$RC"
            rm -f "$TMP"
            echo ""
            echo "✓ Removed PATH entry from $RC"
        fi
    done
fi

echo ""
echo "  The library stays in ~/.local/share/cxbooks. Delete that folder too if you do not want it."
echo "✓ cxbooks uninstalled."
