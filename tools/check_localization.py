#!/usr/bin/env python3
"""检查简体中文资源与默认资源的键、占位符和代码引用。"""
from collections import Counter
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET

PROJECT = Path(__file__).resolve().parents[1]
ROOTS = (PROJECT / 'ROMVault', PROJECT / 'RomVaultCore')
PLACEHOLDER = re.compile(r'(?<!\{)\{(\d+)(?:,[^}:]+)?(?::[^}]*)?\}(?!\})')


def read_resources(path, errors):
    values = {}
    try:
        root = ET.parse(path).getroot()
        for item in root.findall('data'):
            name = item.get('name')
            if not name or name in values:
                errors.append(f'{path}: 资源键缺失或重复：{name}')
                continue
            values[name] = item.findtext('value')
    except (ET.ParseError, OSError) as exc:
        errors.append(f'{path}: {exc}')
    return values


def main():
    errors = []
    files = sorted(path for root in ROOTS for path in root.rglob('*.zh-Hans.resx')
                   if not {'bin', 'obj'}.intersection(path.parts))
    if not files:
        errors.append('没有找到简体中文资源')
    count = 0
    for translated in files:
        neutral = translated.with_name(translated.name.replace('.zh-Hans.resx', '.resx'))
        english = read_resources(neutral, errors)
        chinese = read_resources(translated, errors)
        for key, value in chinese.items():
            count += 1
            if key not in english:
                errors.append(f'{translated}: {key} 缺少默认资源')
            elif not value:
                errors.append(f'{translated}: {key} 的译文为空')
            elif Counter(PLACEHOLDER.findall(value)) != Counter(PLACEHOLDER.findall(english[key] or '')):
                errors.append(f'{translated}: {key} 的格式化占位符与默认资源不一致')
        stem = translated.name[:-len('.zh-Hans.resx')]
        code = translated.with_name(stem + '.cs')
        designer = translated.with_name(stem + '.Designer.cs')
        if code.exists():
            for expression in re.findall(r'UiStrings\.GetString\(([^)]*)\)', code.read_text(encoding='utf-8-sig')):
                for key in re.findall(r'"([^" ]+)"', expression.split(',', 1)[0]):
                    if key not in english:
                        errors.append(f'{code}: UiStrings 引用了不存在的默认资源 {key}')
        if designer.exists():
            for name in re.findall(r'resources\.ApplyResources\((?:this\.)?\w+,\s*"([\w$]+)"\)', designer.read_text(encoding='utf-8-sig')):
                if not any(key.startswith(name + '.') for key in english):
                    errors.append(f'{designer}: 控件 {name} 缺少默认资源')
    core = PROJECT / 'RomVaultCore'
    core_strings = read_resources(core / 'CoreText.resx', errors) if (core / 'CoreText.resx').exists() else {}
    for code in core.rglob('*.cs'):
        if {'bin', 'obj'}.intersection(code.parts):
            continue
        for key in re.findall(r'CoreText\.(?:Get|Format)\("([\w]+)"', code.read_text(encoding='utf-8-sig')):
            if key not in core_strings:
                errors.append(f'{code}: CoreText 引用了不存在的默认资源 {key}')
    if errors:
        print('\n'.join(errors), file=sys.stderr)
        return 1
    print(f'简体中文资源检查通过：{len(files)} 个文件，{count} 个译文键')
    return 0


if __name__ == '__main__':
    sys.exit(main())
