#!/usr/bin/env python3
"""Report bundled translation coverage for both platform UIs; requires Python 3."""
import json
import re
import sys
from pathlib import Path

root = Path(__file__).resolve().parent.parent
catalog = json.loads((root / 'macos/Sources/SwitcherCore/Resources/Translations.json').read_text())
patterns = [
    (root / 'macos/Sources', r'\bL\("((?:[^"\\]|\\.)*)"\)', '*.swift'),
    (root / 'windows/VsCodeWindowSwitcher', r'\bLocalization\.Get\("((?:[^"\\]|\\.)*)"\)', '*.cs'),
]
keys = set()
for directory, pattern, glob in patterns:
    for path in directory.rglob(glob):
        for match in re.finditer(pattern, path.read_text()):
            keys.add(json.loads('"' + match.group(1) + '"'))

required = set(json.loads((root / 'macos/Sources/SwitcherCore/Resources/RequiredKeys.json').read_text()))
if keys != required:
    print(f'RequiredKeys.json is out of date: {len(keys-required)} missing, {len(required-keys)} obsolete.', file=sys.stderr)
    sys.exit(1)

swift_languages = set(re.findall(r'\("([\w-]+)", "[^\"]+"\)', (root / 'macos/Sources/SwitcherCore/Localization.swift').read_text()))
windows_languages = set(re.findall(r'new\("([\w-]+)", "[^\"]+"\)', (root / 'windows/VsCodeWindowSwitcher/Localization.cs').read_text()))
if swift_languages != windows_languages or swift_languages != set(catalog) | {'ru'}:
    print('Language lists and bundled catalog differ.', file=sys.stderr)
    sys.exit(1)

print(f'{len(keys)} text keys across macOS and Windows (Russian is the source language).')
for language, translations in catalog.items():
    missing = keys - translations.keys()
    print(f'{language:6} {len(keys)-len(missing):3}/{len(keys)} translated; {len(missing):3} missing')
    for key, value in translations.items():
        if not isinstance(value, str) or not value.strip():
            print(f'{language}: empty translation for {key!r}', file=sys.stderr)
            sys.exit(1)
        if key.startswith((' ', '\n')) and not value.startswith(key[0]):
            print(f'{language}: missing leading whitespace for {key!r}', file=sys.stderr)
            sys.exit(1)
        for token in ['VS Code', 'Claude Code', 'macOS', 'Windows', 'Ctrl+Alt+W', '⌘⌥↑', '🚀']:
            if token in key and token not in value:
                print(f'{language}: {token!r} missing from {key!r}', file=sys.stderr)
                sys.exit(1)

review_required = set(json.loads((root / 'macos/Sources/SwitcherCore/Resources/ReviewRequired.json').read_text()))
if not review_required <= set(catalog):
    print('ReviewRequired.json contains unknown language codes.', file=sys.stderr)
    sys.exit(1)
if review_required:
    print('Needs language review:', ', '.join(sorted(review_required)))
if '--check' in sys.argv and (review_required or any(keys - translations.keys() for translations in catalog.values())):
    sys.exit(1)
