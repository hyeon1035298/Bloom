"""The A2UI conformance cases Bloom's live cards are held to, as JSON vectors both renderer cores read.

  python -I tools/a2ui_vectors.py <a2ui checkout>          write src/Bloom/Board/A2ui/Vectors/*.json from it
  python -I tools/a2ui_vectors.py <a2ui checkout> --check  the same, but only compare with the files there

The checkout is github.com/a2ui-project/a2ui at PINNED_COMMIT (protocol v1.0). Only its YAML is read; nothing in it is
run. PyYAML is not used: `Yaml` below reads the subset of YAML those suite files are written in (block mappings and
sequences, flow collections, plain, quoted and folded scalars, comments) and stops with the file and line on anything
else, so a newer suite that needs more is noticed instead of misread.

Each suite becomes Vectors/<suite>.json: {"source", "commit", "cases": [...]}. A case keeps the suite's own fields (the
`action` it exercises, its messages or steps, `expect`), changed only so a runner in any language reads one shape:
`description` and `features` are dropped, `expect_error` is written `expectError`, the protocol version is the
top-level `protocolVersion`, test catalogs are inlined under `catalogs`, placeholder catalog ids are listed in
`catalogAliases` as stand-ins for the basic catalog, and a pre-1.0 form read as its 1.0 spelling leaves a `readAs`
note on the case. Cases Bloom does not run are left out of the suite files and listed in
Vectors/skips.json with the reason; Vectors/bloom-board.json holds Bloom's own cases for its catalog, in the same shape.
"""
import json
import os
import re
import sys

PINNED_COMMIT = 'bca22d08d6370835e4aab877d4ec5d7cd11b4511'
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, 'src', 'Bloom', 'Board', 'A2ui', 'Vectors')
SUITES = ['data_model', 'data_model_pointers', 'expressions', 'functions', 'index_function', 'validation_result',
          'reserved_keys', 'actions', 'message_processor_v1_0']


# a raw line break inside a quoted scalar, and an escaped one that joins the lines without a space
BREAK, JOIN = '\x00BREAK', '\x00JOIN'


class YamlError(Exception):
    pass


class Yaml:
    """A reader for the YAML subset the conformance suites use (see the module text)."""

    PLAIN_INT = re.compile(r'^[-+]?[0-9]+$')
    PLAIN_FLOAT = re.compile(r'^[-+]?(\.[0-9]+|[0-9]+(\.[0-9]*)?)([eE][-+]?[0-9]+)?$')
    SIMPLE_ESCAPES = {'0': '\0', 'a': '\a', 'b': '\b', 't': '\t', '\t': '\t', 'n': '\n', 'v': '\v', 'f': '\f',
                      'r': '\r', 'e': '\x1b', ' ': ' ', '"': '"', '/': '/', '\\': '\\', 'N': '\x85',
                      '_': '\xa0', 'L': ' ', 'P': ' '}
    HEX_ESCAPES = {'x': 2, 'u': 4, 'U': 8}

    def __init__(self, text, where):
        self.where = where
        self.lines = []
        for number, raw in enumerate(text.replace('\r\n', '\n').split('\n'), 1):
            body = raw.lstrip(' ')
            if body.startswith('\t'):
                self.fail(number, 'a tab in the indentation')
            self.lines.append([len(raw) - len(body), body, number])
        self.i = 0

    def fail(self, number, what):
        raise YamlError(f'{self.where}:{number}: {what}')

    # ---- lines

    @staticmethod
    def blank(body):
        return body == '' or body.startswith('#')

    def next_meaningful(self):
        while self.i < len(self.lines) and self.blank(self.lines[self.i][1]):
            self.i += 1
        return self.lines[self.i] if self.i < len(self.lines) else None

    def document(self):
        line = self.next_meaningful()
        if line is None:
            return None
        if line[1].startswith('---') or line[1].startswith('%'):
            self.fail(line[2], 'documents and directives are not read')
        value = self.block(line[0])
        line = self.next_meaningful()
        if line is not None:
            self.fail(line[2], 'text after the document')
        return value

    def block(self, indent):
        line = self.next_meaningful()
        if line is None or line[0] < indent:
            return None
        if line[1] == '-' or line[1].startswith('- '):
            return self.sequence(line[0])
        if self.key_of(line[1], line[2]) is not None:
            return self.mapping(line[0])
        self.i += 1
        return self.inline(line[1], line[0] - 1, line[2])

    def sequence(self, indent):
        items = []
        while True:
            line = self.next_meaningful()
            if line is None or line[0] < indent:
                return items
            if line[0] > indent or not (line[1] == '-' or line[1].startswith('- ')):
                self.fail(line[2], 'a sequence item was expected')
            rest = line[1][1:]
            item = rest.lstrip(' ')
            column = indent + 1 + len(rest) - len(item)
            if item == '' or item.startswith('#'):
                self.i += 1
                items.append(self.block(indent + 1))
            elif item.startswith('- ') or self.key_of(item, line[2]) is not None:
                line[0], line[1] = column, item  # the item's own block starts on this line
                items.append(self.block(column))
            else:
                self.i += 1
                items.append(self.inline(item, indent, line[2]))

    def mapping(self, indent):
        result = {}
        while True:
            line = self.next_meaningful()
            if line is None or line[0] < indent:
                return result
            if line[0] > indent:
                self.fail(line[2], 'unexpected indentation')
            found = self.key_of(line[1], line[2])
            if found is None:
                self.fail(line[2], 'a mapping key was expected')
            key, rest = found
            if key in result:
                self.fail(line[2], f'duplicate key {key!r}')
            self.i += 1
            rest = rest.strip(' ')
            if rest == '' or rest.startswith('#'):
                following = self.next_meaningful()
                if following is not None and following[0] > indent:
                    result[key] = self.block(following[0])
                elif following is not None and following[0] == indent and (following[1] == '-' or following[1].startswith('- ')):
                    result[key] = self.sequence(indent)
                else:
                    result[key] = None
            else:
                result[key] = self.inline(rest, indent, line[2])

    def key_of(self, body, number):
        """(key, text after the colon) when `body` starts a mapping entry, else None."""
        if body[:1] in ('"', "'"):
            text, end = self.quoted_on_line(body, number)
            if end is None:
                return None
            after = body[end:]
            if after.startswith(':') and (len(after) == 1 or after[1] in ' \t'):
                return text, after[1:]
            return None
        if body[:1] in ('[', '{', '#', '&', '*', '!', '|', '>', '%', '@', '`', '?') or body.startswith('- '):
            if body.startswith('? '):
                self.fail(number, 'complex keys are not read')
            return None
        match = re.match(r'^([^:#]+?):(?: |$)', body)
        if not match:
            return None
        value = self.plain(match.group(1).strip(), number)
        if not isinstance(value, str):
            self.fail(number, f'a key that is not a string: {key!r}')
        return value, body[match.end():] if body[match.end() - 1] == ' ' else ''

    def quoted_on_line(self, body, number):
        """The quoted scalar at the start of `body` and the index after it, or (None, None) if it does not close."""
        try:
            return self.quoted(body, 0, number)
        except _Unclosed:
            return None, None

    # ---- scalars and flow values

    def inline(self, text, parent_indent, number):
        """A value that starts on the current line after a key or dash, read through its continuation lines."""
        head = text[:1]
        if head in ('&', '*', '!', '%', '@', '`', '|') or text.startswith('? '):
            self.fail(number, f'unsupported YAML ({text[:12]!r})')
        if head == '>':
            return self.folded(text, parent_indent, number)
        if head in ('[', '{', '"', "'"):
            buffer = text
            while True:
                try:
                    if head in ('[', '{'):
                        value, end = self.flow(buffer, 0, number)
                    else:
                        value, end = self.quoted(buffer, 0, number)
                    break
                except _Unclosed:
                    line = self.lines[self.i] if self.i < len(self.lines) else None
                    if line is None or (line[1] != '' and line[0] <= parent_indent):
                        self.fail(number, 'an unclosed flow value or quoted scalar')
                    buffer += '\n' + line[1]
                    self.i += 1
            rest = buffer[end:].strip(' \n')
            if rest and not rest.startswith('#'):
                self.fail(number, f'text after a value: {rest[:20]!r}')
            return value
        parts = [self.cut_comment(text)]
        while self.i < len(self.lines):
            indent, body, _ = self.lines[self.i]
            if body == '' or body.startswith('#') or indent <= parent_indent:
                break
            parts.append(self.cut_comment(body))
            self.i += 1
        return self.plain(' '.join(p.strip() for p in parts), number)

    @staticmethod
    def cut_comment(text):
        at = text.find(' #')
        return text if at < 0 else text[:at]

    def folded(self, header, parent_indent, number):
        match = re.match(r'^>(-?)\s*(#.*)?$', header)
        if not match:
            self.fail(number, f'unsupported block scalar header {header!r}')
        strip = match.group(1) == '-'
        lines, block_indent = [], None
        while self.i < len(self.lines):
            indent, body, line_number = self.lines[self.i]
            if body == '':
                lines.append(None)
                self.i += 1
                continue
            if indent <= parent_indent:
                break
            if block_indent is None:
                block_indent = indent
            if indent != block_indent:
                self.fail(line_number, 'more-indented lines in a folded scalar are not read')
            lines.append(body)
            self.i += 1
        while lines and lines[-1] is None:
            lines.pop()
        text = ''
        for index, body in enumerate(lines):
            if body is None:
                text += '\n'
            elif index == 0 or lines[index - 1] is None:
                text += body
            else:
                text += ' ' + body
        return text if strip or text == '' else text + '\n'

    def quoted(self, text, start, number):
        quote = text[start]
        out, i = [], start + 1
        while True:
            if i >= len(text):
                raise _Unclosed()
            c = text[i]
            if quote == "'":
                if c == "'":
                    if text[i + 1:i + 2] == "'":
                        out.append("'")
                        i += 2
                        continue
                    return self.fold_quoted(out), i + 1
                out.append(BREAK if c == '\n' else c)
                i += 1
                continue
            if c == '"':
                return self.fold_quoted(out), i + 1
            if c == '\\':
                if i + 1 >= len(text):
                    raise _Unclosed()
                e = text[i + 1]
                if e == '\n':
                    out.append(JOIN + BREAK)
                    i += 2
                    continue
                if e in self.SIMPLE_ESCAPES:
                    out.append(self.SIMPLE_ESCAPES[e])
                    i += 2
                    continue
                if e in self.HEX_ESCAPES:
                    size = self.HEX_ESCAPES[e]
                    digits = text[i + 2:i + 2 + size]
                    if len(digits) != size or not re.fullmatch(r'[0-9a-fA-F]+', digits):
                        self.fail(number, f'a bad \\{e} escape')
                    out.append(chr(int(digits, 16)))
                    i += 2 + size
                    continue
                self.fail(number, f'an unknown escape \\{e}')
            out.append(BREAK if c == '\n' else c)
            i += 1

    @staticmethod
    def fold_quoted(chars):
        """A quoted scalar's text: surrogate pairs joined, and its line breaks (not escaped ones) folded as YAML does."""
        text = ''.join(chars)
        text = re.sub('[\ud800-\udbff][\udc00-\udfff]',
                      lambda m: m.group(0).encode('utf-16', 'surrogatepass').decode('utf-16'), text)
        if BREAK not in text:
            return text
        lines = text.split(BREAK)
        joined = lines[0].rstrip(' \t')
        empties = 0
        for line in lines[1:]:
            body = line.strip(' \t')
            if body == '':
                empties += 1
                continue
            if joined.endswith(JOIN):
                joined = joined[:-len(JOIN)] + ('\n' * empties) + line.lstrip(' \t')
            else:
                joined += ('\n' * empties if empties else ' ') + body
            empties = 0
        return joined.replace(JOIN, '')

    def flow(self, text, i, number):
        i = self.skip_flow_space(text, i)
        if i >= len(text):
            raise _Unclosed()
        c = text[i]
        if c == '[':
            items, i = [], self.skip_flow_space(text, i + 1)
            while True:
                if i >= len(text):
                    raise _Unclosed()
                if text[i] == ']':
                    return items, i + 1
                value, i = self.flow(text, i, number)
                i = self.skip_flow_space(text, i)
                if i < len(text) and text[i] == ':':
                    self.fail(number, 'a mapping inside a flow sequence is not read')
                items.append(value)
                i = self.flow_separator(text, i, ']', number)
        if c == '{':
            result, i = {}, self.skip_flow_space(text, i + 1)
            while True:
                if i >= len(text):
                    raise _Unclosed()
                if text[i] == '}':
                    return result, i + 1
                if text[i] in ('"', "'"):
                    key, i = self.quoted(text, i, number)
                else:
                    match = re.compile(r'[^:,\]{}\[\n#]+').match(text, i)
                    if not match:
                        self.fail(number, 'a flow mapping key was expected')
                    key, i = self.plain(match.group(0).strip(), number), match.end()
                    if not isinstance(key, str):
                        self.fail(number, f'a key that is not a string: {key!r}')
                i = self.skip_flow_space(text, i)
                if i >= len(text):
                    raise _Unclosed()
                if text[i] != ':':
                    self.fail(number, 'a flow mapping needs key: value')
                if key in result:
                    self.fail(number, f'duplicate key {key!r}')
                value, i = self.flow(text, i + 1, number)
                result[key] = value
                i = self.flow_separator(text, self.skip_flow_space(text, i), '}', number)
        if c in ('"', "'"):
            return self.quoted(text, i, number)
        if c in ('&', '*', '!', '|', '>', '%', '@', '`', '?'):
            self.fail(number, f'unsupported YAML in a flow value ({c})')
        match = re.compile(r'(?:[^,\]}\n:#]|:(?=[^ ,\]}\n])|(?<! )#)+').match(text, i)
        if not match:
            self.fail(number, 'a flow value was expected')
        return self.plain(match.group(0).strip(), number), match.end()

    def flow_separator(self, text, i, close, number):
        if i >= len(text):
            raise _Unclosed()
        if text[i] == ',':
            return self.skip_flow_space(text, i + 1)
        if text[i] != close:
            self.fail(number, f'expected , or {close} in a flow value')
        return i

    @staticmethod
    def skip_flow_space(text, i):
        while i < len(text):
            if text[i] in ' \t\n':
                i += 1
            elif text[i] == '#' and (i == 0 or text[i - 1] in ' \t\n'):
                end = text.find('\n', i)
                i = len(text) if end < 0 else end
            else:
                break
        return i

    def plain(self, text, number):
        if text in ('', '~', 'null', 'Null', 'NULL'):
            return None
        if text in ('true', 'True', 'TRUE'):
            return True
        if text in ('false', 'False', 'FALSE'):
            return False
        if self.PLAIN_INT.match(text):
            return int(text)
        if re.match(r'^0o[0-7]+$', text):
            return int(text[2:], 8)
        if re.match(r'^0x[0-9a-fA-F]+$', text):
            return int(text[2:], 16)
        if self.PLAIN_FLOAT.match(text):
            return float(text)
        if text.lower() in ('.inf', '-.inf', '+.inf', '.nan'):
            self.fail(number, 'infinity and NaN have no JSON form')
        if text[:1] in ('&', '*', '!', '|', '>', '%', '@', '`'):
            self.fail(number, f'unsupported YAML ({text[:12]!r})')
        return text


class _Unclosed(Exception):
    """A flow value or quoted scalar that continues on the next line."""


def load_yaml(path):
    with open(path, encoding='utf-8') as f:
        return Yaml(f.read(), os.path.basename(path)).document()




BASIC_PATH = 'catalogs/basic/v1/catalog.json'
BASIC_ID = 'https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json'
BOARD_ID = 'urn:bloom:board:catalog:v1'
# validation functions return a boolean before protocol 1.0 and a ValidationResult from it
VALIDATION_FUNCTIONS = {'required', 'regex', 'length', 'numeric', 'email'}
OLD_VERSIONS = {'v0.8', 'v0.9.1', '0.8', '0.9.1'}

# Cases Bloom does not run, by name. The groups in skip_reason() cover the rest.
HARNESS_FUNCTION = 'a function the reference test harness registers at run time; a board\'s functions are fixed by its built-in catalogs'
SCHEMA_ONLY = 'a test catalog declares the function with no implementation; every function in a board\'s built-in catalogs has one'
SKIPS = {
    'test_action_function_call_local_mutation_no_event_dispatched': HARNESS_FUNCTION,
    'test_v10_function_call_naming_catalog_with_valid_args': SCHEMA_ONLY,
    'test_v10_strict_function_call_to_schema_only_function_of_surface_catalog': SCHEMA_ONLY,
    'test_v10_nested_call_in_args_naming_its_catalog': SCHEMA_ONLY,
    'test_v10_calls_in_lists_naming_their_catalog': SCHEMA_ONLY,
    'test_v10_component_catalog_override': 'non-strict processing of components no catalog declares; a board always checks strictly',
    'test_v10_call_to_undeclared_function_without_strict_mode_accepted': 'non-strict processing of an undeclared function; a board always checks strictly',
    'test_v10_inline_catalog_id_and_metadata_standard_only_beside_inline_id':
        'pre-1.0 component keys "catalogId" and "metadata" declared inline beside "id"; protocol 1.0 writes "@catalogId" and "@metadata"',
}
# Pre-1.0 component keys protocol 1.0 writes with "@", read as such where the component's schema does not declare them
LEGACY_COMPONENT_KEYS = ('catalogId', 'metadata')


def walk(node):
    yield node
    if isinstance(node, dict):
        for value in node.values():
            yield from walk(value)
    elif isinstance(node, list):
        for value in node:
            yield from walk(value)


def has_old_binding(node):
    """Whether a value uses the pre-1.0 binding form {"path": ...} (1.0 writes {"@path": ...})."""
    return any(isinstance(n, dict) and set(n) == {'path'} and isinstance(n['path'], str) for n in walk(node))


def expects_category(case, category):
    return any(isinstance(n, dict) and n.get('category') == category for n in walk(case))


def skip_reason(suite, case):
    if case['name'] in SKIPS:
        return SKIPS[case['name']]
    version = case.get('protocolVersion')
    if version in OLD_VERSIONS:
        return f'protocol version {version}; a board speaks protocol 1.0 only'
    if case['action'] in ('get_renderer_capabilities', 'get_renderer_data_model'):
        return 'renderer capability and data-model envelopes are built by the board services, not the core'
    if any(isinstance(n, dict) and 'validationConfig' in n for n in walk(case)):
        return 'per-call validationConfig: a board always checks strictly'
    if any(p != BASIC_PATH and 'v0_9' in p for p in case.get('catalogPaths', [])):
        return 'the v0.9 basic catalog; a board ships only basic v1'
    if suite == 'functions' and version == 'v0.9' and has_old_binding(case.get('args')):
        return 'pre-1.0 binding form {"path"}; protocol 1.0 writes {"@path"}'
    if suite == 'actions':
        payload = case.get('actionPayload') or {}
        if 'event' not in payload and 'functionCall' not in payload:
            return 'pre-1.0 action shorthand {"name", "context"}; protocol 1.0 wraps it in "event"'
        if has_old_binding(payload):
            return 'pre-1.0 binding form {"path"}; protocol 1.0 writes {"@path"}'
        if case.get('metadata') is not None:
            return 'action metadata extensions: a board sends actions without renderer metadata'
    return None


def rename_errors(node):
    if isinstance(node, dict):
        return {('expectError' if k == 'expect_error' else k): rename_errors(v) for k, v in node.items()}
    if isinstance(node, list):
        return [rename_errors(v) for v in node]
    return node


def catalog_ids(case):
    ids = set()
    for n in walk(case):
        if not isinstance(n, dict):
            continue
        if isinstance(n.get('createSurface'), dict) and isinstance(n['createSurface'].get('catalogId'), str):
            ids.add(n['createSurface']['catalogId'])
        if isinstance(n.get('@catalogId'), str):
            ids.add(n['@catalogId'])
        if '@call' in n and isinstance(n.get('catalogId'), str):
            ids.add(n['catalogId'])
    surface = case.get('surface')
    if isinstance(surface, dict) and isinstance(surface.get('catalogId'), str):
        ids.add(surface['catalogId'])
    if isinstance(case.get('catalogId'), str):
        ids.add(case['catalogId'])
    return ids


def normalize(suite, case, repo):
    c = rename_errors({k: v for k, v in case.items() if k not in ('description', 'features')})
    catalog = c.pop('catalog', None)
    version = c.get('protocolVersion') or (catalog or {}).get('protocolVersion')
    fixtures = []
    if isinstance(catalog, dict) and ('catalogId' in catalog or 'components' in catalog or 'functions' in catalog):
        fixtures.append(catalog)
    for path in c.pop('catalogPaths', []):
        if path != BASIC_PATH:
            with open(os.path.join(repo, path), encoding='utf-8') as f:
                fixtures.append(json.load(f))
    fixtures.extend(c.pop('catalogs', []))
    for fixture in fixtures:
        # a case's own test catalog is for the case's version even when it leaves protocolVersion out
        if 'protocolVersion' not in fixture and version in ('1.0', None):
            fixture['protocolVersion'] = '1.0'
    # a 1.0 fixture with no components or functions only names a catalog; it stands for the basic catalog
    placeholders = [f.get('catalogId') for f in fixtures if 'catalogId' in f and f.get('protocolVersion') == '1.0' and not f.get('components') and not f.get('functions')]
    fixtures = [f for f in fixtures if f.get('catalogId') not in placeholders]
    if fixtures:
        c['catalogs'] = fixtures
    if rewrite_catalog_ids(c, fixtures):
        c['readAs'] = 'a bare component "catalogId" or "metadata" its schema does not declare is read as "@catalogId" or "@metadata" (pre-1.0 keys)'
    if suite == 'functions' and c['action'] == 'evaluate_function' and version != '1.0':
        if c.get('function') in VALIDATION_FUNCTIONS and isinstance(c.get('expect'), bool):
            c['expect'] = {'valid': c['expect']}
        c['readAs'] = f'{version or "unversioned"} case read as protocol 1.0 (a boolean result of a validation function is its ValidationResult)'
        version = '1.0'
    if version:
        c['protocolVersion'] = version
    known = {BASIC_ID, BOARD_ID} | {f.get('catalogId') for f in fixtures}
    unknown = sorted(i for i in catalog_ids(c) if i not in known and i not in placeholders)
    if expects_category(c, 'CatalogError'):
        unknown = []
    # placeholder ids ("basic", "test-catalog-v10") stand for the basic catalog, as the harness guide allows
    aliases = sorted(set(placeholders) | set(unknown))
    if aliases:
        c['catalogAliases'] = aliases
    return c


def declares(component, key, fixtures):
    """Whether a test catalog's schema for `component` declares property `key` anywhere (combiner branches too)."""
    schemas = [(f.get('components') or {}).get(component) for f in fixtures]
    return any(isinstance(n, dict) and isinstance(n.get('properties'), dict) and key in n['properties']
               for s in schemas if s for n in walk(s))


def rewrite_catalog_ids(case, fixtures):
    """Renames a component's bare "catalogId" or "metadata" to its "@" form unless a test catalog declares it."""
    changed = False
    for n in walk(case):
        if not isinstance(n, dict) or not isinstance(n.get('updateComponents'), dict):
            continue
        for component in n['updateComponents'].get('components') or []:
            if not isinstance(component, dict):
                continue
            for key in LEGACY_COMPONENT_KEYS:
                if key in component and '@' + key not in component and not declares(component.get('component'), key, fixtures):
                    component['@' + key] = component.pop(key)
                    changed = True
    return changed


def dump(value):
    return json.dumps(value, ensure_ascii=False, indent=1) + '\n'


def build(repo):
    files, skips = {}, []
    for suite in SUITES:
        cases = []
        for case in load_yaml(os.path.join(repo, 'conformance', 'core', suite + '.yaml')):
            reason = skip_reason(suite, case)
            if reason:
                skips.append({'suite': suite, 'case': case['name'], 'reason': reason})
            else:
                cases.append(normalize(suite, case, repo))
        files[suite + '.json'] = dump({'suite': suite, 'source': f'conformance/core/{suite}.yaml', 'commit': PINNED_COMMIT, 'cases': cases})
    files['skips.json'] = dump({'commit': PINNED_COMMIT, 'skips': skips})
    return files


def main():
    args = [a for a in sys.argv[1:] if a != '--check']
    if len(args) != 1:
        raise SystemExit(__doc__)
    files = build(args[0])
    if '--check' in sys.argv:
        stale = []
        for name, text in files.items():
            path = os.path.join(OUT, name)
            if not os.path.exists(path) or open(path, encoding='utf-8').read() != text:
                stale.append(name)
        if stale:
            raise SystemExit('out of date: ' + ', '.join(stale))
        print('vectors up to date')
        return
    os.makedirs(OUT, exist_ok=True)
    for name, text in files.items():
        with open(os.path.join(OUT, name), 'w', encoding='utf-8', newline='\n') as f:
            f.write(text)
    print(f"wrote {len(files)} files; skipped {len(json.loads(files['skips.json'])['skips'])} cases")


if __name__ == '__main__':
    main()
