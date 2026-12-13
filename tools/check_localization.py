#!/usr/bin/env python3
"""检查简体中文资源与默认资源的键、占位符和代码引用。"""
from collections import Counter
import ast
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET

PROJECT = Path(__file__).resolve().parents[1]
ROOTS = (PROJECT / 'ROMVault', PROJECT / 'RomVaultCore', PROJECT / 'SAM' / 'TrrntZipUICore')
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
        designer = next((path for path in translated.parent.iterdir()
                         if path.name.lower() == (stem + '.Designer.cs').lower()),
                        translated.with_name(stem + '.Designer.cs'))
        if code.exists():
            for expression in re.findall(r'UiStrings\.GetString\(([^)]*)\)', code.read_text(encoding='utf-8-sig')):
                if re.search(r'"\s*\+', expression):
                    continue
                for key in re.findall(r'"([^" ]+)"', expression.split(',', 1)[0]):
                    if key not in english:
                        errors.append(f'{code}: UiStrings 引用了不存在的默认资源 {key}')
        if designer.exists():
            designer_text = designer.read_text(encoding='utf-8-sig')
            for name in re.findall(r'resources\.ApplyResources\((?:this\.)?\w+,\s*"([\w$]+)"\)', designer_text):
                if not any(key.startswith(name + '.') for key in english):
                    errors.append(f'{designer}: 控件 {name} 缺少默认资源')
            for key in re.findall(r'resources\.GetString\("([\w]+)"\)', designer_text):
                if key not in english:
                    errors.append(f'{designer}: resources 引用了不存在的默认资源 {key}')
    core = PROJECT / 'RomVaultCore'
    core_strings = read_resources(core / 'CoreText.resx', errors) if (core / 'CoreText.resx').exists() else {}
    for code in core.rglob('*.cs'):
        if {'bin', 'obj'}.intersection(code.parts):
            continue
        for key in re.findall(r'CoreText\.(?:Get|Format)\("([\w]+)"', code.read_text(encoding='utf-8-sig')):
            if key not in core_strings:
                errors.append(f'{code}: CoreText 引用了不存在的默认资源 {key}')
    sam = PROJECT / 'SAM' / 'TrrntZipUICore'
    sam_flags = (PROJECT / 'SAM' / 'TrrntZip' / 'TrrntZipStatus.cs').read_text(encoding='utf-8-sig')
    for resource in ('FrmTrrntzip.resx', 'FrmTrrntzip.zh-Hans.resx'):
        values = read_resources(sam / resource, errors)
        for name in re.findall(r'^\s*(\w+)\s*=\s*\d+', sam_flags, re.MULTILINE):
            if 'Status_' + name not in values:
                errors.append(f'{sam / resource}: 状态 {name} 缺少资源')
    sam_code = (sam / 'FrmTrrntzip.cs').read_text(encoding='utf-8-sig')
    marker = 'string[,] ErrorPrefixes ='
    block = sam_code.split(marker, 1)[1].split('};', 1)[0] if marker in sam_code else ''
    mappings = re.findall(r'\{\s*("(?:[^"\\]|\\.)*")\s*,\s*"(Error\w+)"\s*\}', block)
    neutral = read_resources(sam / 'FrmTrrntzip.resx', errors)
    translated = read_resources(sam / 'FrmTrrntzip.zh-Hans.resx', errors)
    if not mappings:
        errors.append('SAM 错误前缀映射为空')
    for prefix, key in mappings:
        if neutral.get(key) != ast.literal_eval(prefix):
            errors.append(f'SAM 错误前缀 {key} 与英文资源不一致')
        if not translated.get(key):
            errors.append(f'SAM 错误前缀 {key} 缺少中文资源')
    if errors:
        print('\n'.join(errors), file=sys.stderr)
        return 1
    print(f'简体中文资源检查通过：{len(files)} 个文件，{count} 个译文键')
    return 0


if __name__ == '__main__':
    sys.exit(main())
