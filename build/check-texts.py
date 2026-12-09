"""Static checks for the bot's localization files.

Every JSON file under DATA_DIR named <group>.<locale>.json belongs to <group>
(e.g. messages.cs.json, commands.en-US.json). For each group this checks that:

- the group has exactly the locales in EXPECTED_LOCALES,
- every file has the same set of keys,
- every key uses the same {n} placeholder indexes in every locale,
- no value is an empty string,
- and, for the commands group only, that names, descriptions and choice labels
  fit Discord's limits for slash-command metadata.

Every failure is printed on its own line; the script exits 1 if there were any.
Run it from the repository root: python3 build/check-texts.py
"""

import json
import os
import re
import sys

DATA_DIR = "src/Bot/GrillBot.Data/Resources"

# Must match Locales.Supported in src/Core/GrillBot.Core/Localization/Locales.cs.
EXPECTED_LOCALES = ["cs", "en-US", "en-GB", "pl", "uk", "ru"]

# The group holding Discord slash-command metadata (JsonLocalizationManager format).
COMMANDS_GROUP = "commands"

# Keys under these prefixes may be empty on purpose. GuildHelper.GetFeatures
# (src/Bot/GrillBot.Common/Helpers/GuildHelper.cs) drops empty texts, so an
# empty value hides that guild feature from the /guild info output.
ALLOWED_EMPTY_PREFIXES = {"messages": ["GuildModule/GetInfo/Features/"]}

PLACEHOLDER_RE = re.compile(r"\{(\d+)(?:[:,][^}]*)?\}")

COMMAND_NAME_MAX = 32
DESCRIPTION_MAX = 100
CHOICE_NAME_MAX = 100

failures: list[str] = []


def fail(message: str) -> None:
    failures.append(message)


def get_json_files() -> list[str]:
    result = []
    for root, _, filenames in os.walk(DATA_DIR):
        for filename in filenames:
            if filename.endswith(".json"):
                result.append(os.path.join(root, filename).replace("\\", "/"))
    return sorted(result)


def group_files(files: list[str]) -> dict[str, dict[str, str]]:
    """Returns {group: {locale: path}} for every <group>.<locale>.json file."""
    result: dict[str, dict[str, str]] = {}
    for path in files:
        parts = os.path.basename(path).split(".")
        if len(parts) < 3:
            continue
        group, locale = parts[0], ".".join(parts[1:-1])
        locales = result.setdefault(group, {})
        if locale in locales:
            fail(f"{path}: duplicate {group} file for locale {locale} (also {locales[locale]})")
            continue
        locales[locale] = path
    return result


def load_json(path: str):
    try:
        with open(path, encoding="utf-8-sig") as json_file:
            return json.load(json_file)
    except (OSError, ValueError) as e:
        fail(f"{path}: cannot read JSON: {e}")
        return None


def flatten(node: dict, prefix: str = "") -> dict:
    """Flattens nested objects into {"A/B/C": value}."""
    result = {}
    for key, value in node.items():
        path = f"{prefix}/{key}" if prefix else key
        if isinstance(value, dict):
            result.update(flatten(value, path))
        else:
            result[path] = value
    return result


def placeholders(value) -> frozenset:
    if not isinstance(value, str):
        return frozenset()
    return frozenset(int(match) for match in PLACEHOLDER_RE.findall(value))


def format_placeholders(indexes: frozenset) -> str:
    return "{" + ", ".join(str(i) for i in sorted(indexes)) + "}" if indexes else "none"


def check_locale_set(group: str, locales: dict[str, str]) -> None:
    for locale in EXPECTED_LOCALES:
        if locale not in locales:
            fail(f"{DATA_DIR}: missing {group}.{locale}.json")
    for locale, path in sorted(locales.items()):
        if locale not in EXPECTED_LOCALES:
            fail(f"{path}: unexpected locale {locale} (not in EXPECTED_LOCALES)")


def check_key_parity(flat: dict[str, dict]) -> None:
    all_keys = sorted(set().union(*(data.keys() for data in flat.values())))
    for key in all_keys:
        present = [path for path, data in flat.items() if key in data]
        for path, data in flat.items():
            if key not in data:
                others = ", ".join(os.path.basename(p) for p in present)
                fail(f'{path}: missing key "{key}" (present in {others})')


def check_placeholders(flat: dict[str, dict], reference: str) -> None:
    """Compares every locale's placeholders against the reference file's."""
    for key, value in sorted(flat[reference].items()):
        expected = placeholders(value)
        for path, data in flat.items():
            if path == reference or key not in data:
                continue
            actual = placeholders(data[key])
            if actual != expected:
                fail(
                    f'{path}: key "{key}" has placeholders {format_placeholders(actual)}, '
                    f"{os.path.basename(reference)} has {format_placeholders(expected)}"
                )


def check_empty_values(group: str, flat: dict[str, dict]) -> None:
    allowed = tuple(ALLOWED_EMPTY_PREFIXES.get(group, []))
    for path, data in flat.items():
        for key, value in sorted(data.items()):
            if isinstance(value, str) and not value.strip() and not key.startswith(allowed):
                fail(f'{path}: key "{key}" is empty')


def check_discord_limits(path: str, node: dict, key_path: str = "") -> None:
    """Walks the command tree. A node with name + description is a command or
    option; a node with only name is a choice."""
    for key, child in node.items():
        if not key_path and key == "$schema":
            continue
        if not isinstance(child, dict):
            continue
        child_path = f"{key_path}/{key}" if key_path else key
        name = child.get("name")
        if isinstance(name, str):
            if "description" in child:
                check_command_name(path, child_path, name)
                check_length(path, child_path, "description", child["description"], DESCRIPTION_MAX)
            else:
                check_length(path, child_path, "choice name", name, CHOICE_NAME_MAX)
        check_discord_limits(path, child, child_path)


def check_command_name(path: str, key_path: str, name: str) -> None:
    where = f'{path}: key "{key_path}/name"'
    if not 1 <= len(name) <= COMMAND_NAME_MAX:
        fail(f'{where} "{name}" has {len(name)} characters, Discord allows 1-{COMMAND_NAME_MAX}')
    if name != name.lower():
        fail(f'{where} "{name}" must be lowercase')
    invalid = sorted({c for c in name if not (c.isalnum() or c in "-_")})
    if invalid:
        shown = " ".join(repr(c) for c in invalid)
        fail(f'{where} "{name}" contains characters Discord rejects: {shown}')


def check_length(path: str, key_path: str, what: str, value, maximum: int) -> None:
    field = "name" if what == "choice name" else what
    where = f'{path}: key "{key_path}/{field}"'
    if not isinstance(value, str):
        fail(f"{where} must be a string")
    elif not 1 <= len(value) <= maximum:
        fail(f"{where} ({what}) has {len(value)} characters, Discord allows 1-{maximum}")


def check_group(group: str, locales: dict[str, str]) -> None:
    print(f"Checking group {group} ({len(locales)} files: {', '.join(sorted(locales))})")
    check_locale_set(group, locales)

    contents = {}
    for locale, path in sorted(locales.items()):
        content = load_json(path)
        if content is None:
            continue
        if not isinstance(content, dict):
            fail(f"{path}: top level must be a JSON object")
            continue
        contents[path] = content

    if not contents:
        return

    flat = {path: flatten(content) for path, content in contents.items()}
    check_key_parity(flat)

    reference = locales.get("en-US")
    if reference not in flat:
        reference = next(iter(flat))
    check_placeholders(flat, reference)
    check_empty_values(group, flat)

    if group == COMMANDS_GROUP:
        for path, content in contents.items():
            check_discord_limits(path, content)


def main() -> int:
    # Texts are Czech, Polish, Ukrainian, Russian: never crash on a narrow console.
    sys.stdout.reconfigure(errors="backslashreplace")
    if not os.path.isdir(DATA_DIR):
        print(f"{DATA_DIR} not found; run this script from the repository root.")
        return 1

    groups = group_files(get_json_files())
    for group in sorted(groups):
        check_group(group, groups[group])

    if failures:
        print()
        for message in failures:
            print(message)
        print(f"\n{len(failures)} localization check failure(s).")
        return 1

    print("All localization checks passed.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
