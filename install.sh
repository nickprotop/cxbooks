#!/bin/bash
# cxbooks Installer
# Downloads and installs the latest release from GitHub
# Usage: curl -fsSL https://raw.githubusercontent.com/nickprotop/cxbooks/master/install.sh | bash
# Copyright (c) Nikolaos Protopapas. All rights reserved.
# Licensed under the MIT License.

set -e

REPO="nickprotop/cxbooks"
INSTALL_DIR="$HOME/.local/bin"

echo "Installing cxbooks..."

# Detect OS and architecture
OS=$(uname -s)
ARCH=$(uname -m)

case "$OS" in
    Linux)
        case "$ARCH" in
            x86_64)  BINARY="cxbooks-linux-x64" ;;
            aarch64) BINARY="cxbooks-linux-arm64" ;;
            *) echo "Error: Unsupported Linux architecture: $ARCH"; exit 1 ;;
        esac
        ;;
    Darwin)
        case "$ARCH" in
            x86_64)  BINARY="cxbooks-osx-x64" ;;
            arm64)   BINARY="cxbooks-osx-arm64" ;;
            *) echo "Error: Unsupported macOS architecture: $ARCH"; exit 1 ;;
        esac
        ;;
    *)
        echo "Error: Unsupported OS: $OS"
        echo "cxbooks supports Linux and macOS. For Windows, download from GitHub Releases."
        exit 1
        ;;
esac

# Get latest release info
echo "Fetching latest release..."
RELEASE_INFO=$(curl -fsSL "https://api.github.com/repos/$REPO/releases/latest")
TAG=$(echo "$RELEASE_INFO" | grep '"tag_name"' | head -1 | sed 's/.*"tag_name": "\(.*\)".*/\1/')
VERSION="${TAG#v}"

if [ -z "$TAG" ]; then
    echo "Error: Could not determine latest release."
    exit 1
fi

echo "Latest version: $VERSION"

# Download binary
DOWNLOAD_URL="https://github.com/$REPO/releases/download/$TAG/$BINARY"
echo "Downloading $BINARY (~90 MB)..."

mkdir -p "$INSTALL_DIR"

# To a temporary file first, and then in one step into place: a running copy would block writing over it,
# and a broken download must not leave half a program behind.
TMP_BINARY="$INSTALL_DIR/.cxbooks.download.$$"
trap 'rm -f "$TMP_BINARY"' EXIT
curl -fSL --progress-bar "$DOWNLOAD_URL" -o "$TMP_BINARY"
chmod +x "$TMP_BINARY"
mv -f "$TMP_BINARY" "$INSTALL_DIR/cxbooks"
trap - EXIT

# The uninstaller of the same release, so that the two always fit together.
curl -fsSL "https://github.com/$REPO/releases/download/$TAG/uninstall.sh" -o "$INSTALL_DIR/cxbooks-uninstall.sh"
chmod +x "$INSTALL_DIR/cxbooks-uninstall.sh"

# Ensure PATH
if [[ ":$PATH:" != *":$INSTALL_DIR:"* ]]; then
    SHELL_RC=""
    if [ -f "$HOME/.zshrc" ]; then
        SHELL_RC="$HOME/.zshrc"
    elif [ -f "$HOME/.bashrc" ]; then
        SHELL_RC="$HOME/.bashrc"
    fi

    if [ -n "$SHELL_RC" ]; then
        if ! grep -q "$INSTALL_DIR" "$SHELL_RC" 2>/dev/null; then
            echo "export PATH=\"$INSTALL_DIR:\$PATH\"" >> "$SHELL_RC"
            echo "Added $INSTALL_DIR to PATH in $SHELL_RC"
        fi
    fi
fi

echo ""
echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"
echo "  ✓ cxbooks v$VERSION installed!"
echo "━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━"
echo ""
echo "  Binary:  $INSTALL_DIR/cxbooks"
echo ""
echo "  Run:     cxbooks"
echo "  Remove:  cxbooks-uninstall.sh"
echo ""
if ! command -v pdftotext >/dev/null 2>&1; then
    echo "  To read PDFs, install poppler too:"
    if [ "$OS" = "Darwin" ]; then
        echo "    brew install poppler"
    else
        echo "    sudo apt install poppler-utils   (or poppler-utils from your distribution)"
    fi
    echo "  EPUB, Word, web pages and text need nothing else."
    echo ""
fi
if [[ ":$PATH:" != *":$INSTALL_DIR:"* ]]; then
    echo "  Note: Restart your shell or run:"
    echo "    source ~/.bashrc  (or ~/.zshrc)"
fi
