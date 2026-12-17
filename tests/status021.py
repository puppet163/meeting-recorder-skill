# Run with an absolute CLI path and a new test directory. No audio or network.
import hashlib
import html
import json
import os
import subprocess
import sys
import zipfile
from pathlib import Path
from xml.etree import ElementTree

import pymupdf

cli, root = (Path(arg).resolve() for arg in sys.argv[1:])
root.mkdir()
env = {name: os.environ[name] for name in ('SystemRoot', 'WINDIR') if name in os.environ}
env.update(MEETING_HOME=str(root), MEETING_MODELS=str(root / 'models'), TEMP=str(root), TMP=str(root))


def run(*args, data=None, code=0):
    result = subprocess.run([cli, *args], env=env, input=data, encoding='utf-8',
                            capture_output=True, timeout=15, creationflags=0x08000000)
    assert result.returncode == code, (args, result.stdout, result.stderr)
    return json.loads(result.stdout)


def fixture(number, lines):
    ident = f'20000101-000000-000-{number:06x}'
    folder = root / 'meetings' / ident
    folder.mkdir(parents=True)
    for name, text in {'title.txt': '虚构会议', 'state.txt': '已完成', '逐字稿.txt': '\n'.join(lines)}.items():
        (folder / name).write_text(text, encoding='utf-8')
    return ident, folder


def check_notes(response, status):
    path = Path(response['path'])
    assert response['status'] == status
    assert path.name.startswith('未处理-') == (status == '未处理')
    text = path.read_text(encoding='utf-8')
    assert text.startswith(status + '   /   ')
    return text


def check_export(ident, fmt, unprocessed, filename):
    path = Path(run('export', ident, fmt)['path'])
    assert path.name.startswith(filename)
    title = ('未处理 · ' if unprocessed else '') + '虚构会议'
    if fmt == 'html':
        page = html.unescape(path.read_text(encoding='utf-8'))
        assert f'<h1>{title}</h1>' in page
        assert ('<title>未处理' in page) == unprocessed
    elif fmt == 'docx':
        with zipfile.ZipFile(path) as document:
            xml = ElementTree.fromstring(document.read('word/document.xml'))
            assert xml.find('.//{*}t').text == title
    else:
        with pymupdf.open(path) as document:
            assert document[0].get_text().splitlines()[0].strip() == title
    return path


line = '00:00:01  虚构甲  今天确定采用第二版。'
extra = '00:00:02  虚构乙  下次再议。'
mark = {'line': 1, 'kind': '决定', 'quote': '今天确定采用第二版。'}
ident, folder = fixture(1, [line])
for fmt in ('docx', 'pdf'):
    check_export(ident, fmt, True, '未处理-逐字稿-')

transcript_time = (folder / '逐字稿.txt').stat().st_mtime
old = folder / '纪要-20000101-000100-000-000001.md'
legacy = ('会议简报   /   2000.01.01   ·   待核对\n决定  1      任务  0      问题  0      原文  1 段\n'
          '核对记录\n本机模型   ·   规则提取 1 条   ·   忽略无依据标注 0 条   ·   异常批次 1\n')
old.write_text(legacy, encoding='utf-8')
original = old.read_bytes()
page = check_export(ident, 'html', True, '未处理-简报-')
assert '本机模型' not in page.read_text(encoding='utf-8')
check_export(ident, 'docx', True, '未处理-会议记录-')
assert old.read_bytes() == original

check_notes(run('notes', ident), '未处理')
for payload in ('[]', '[{"line":1,"kind":"决定","quote":"虚构证据"}]', '坏 JSON'):
    result = check_notes(run('save-notes', ident, data=payload), '未处理')
    assert 'Agent 标注' not in result
check_export(ident, 'pdf', True, '未处理-会议记录-')

valid = json.dumps([mark], ensure_ascii=False)
check_notes(run('save-notes', ident, data=valid), '待核对 · Agent 标注')
check_export(ident, 'html', False, '简报-')
check_notes(run('notes', ident), '未处理')
check_export(ident, 'html', True, '未处理-简报-')
os.utime(folder / '逐字稿.txt', (transcript_time, transcript_time + 86400))
run('export', ident, 'docx', code=2)
assert old.read_bytes() == original

mixed, _ = fixture(2, [line, extra])
check_notes(run('save-notes', mixed, data=valid), '部分处理 · 待核对 · Agent 标注')
empty, _ = fixture(3, ['00:00:01  虚构甲  大家好。'])
check_notes(run('save-notes', empty, data='[]'), '未处理')

settings = root / 'settings.json'
settings.write_text('{"port":65536,"model":"test"}', encoding='utf-8')
failed = check_notes(run('notes', mixed, 'local'), '未处理')
assert '异常批次 1' in failed and '本机模型' not in failed

prompt = run('evidence', mixed)['prompt']
cache = root / 'analysis-cache'
cache.mkdir(exist_ok=True)


def local_reply(ident, port, numbered_lines, reply, status):
    settings.write_text(json.dumps({'port': port, 'model': 'fixture'}), encoding='utf-8')
    body = ''.join(f'{number} | {text}\r\n' for number, text in numbered_lines)
    key = hashlib.sha256(f'{port}\nfixture\n{prompt}\n{body}'.encode()).hexdigest().upper()
    with (cache / (key + '.txt')).open('x', encoding='utf-8') as entry:
        entry.write(reply)
    return check_notes(run('notes', ident, 'local'), status)


# Out-of-range ports ensure that even a cache miss cannot send a request.
local_reply(mixed, 66001, [(1, line), (2, extra)], '[]', '未处理')
local_reply(mixed, 66002, [(1, line), (2, extra)], valid, '部分处理 · 待核对 · 本机模型')
processed, _ = fixture(4, [line])
local_reply(processed, 66003, [(1, line)], valid, '待核对 · 本机模型')

print('PASS status, mixed results, legacy lookup, stale notes, and HTML/DOCX/PDF filenames and titles')
