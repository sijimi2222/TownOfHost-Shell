"""Copy the actual two game enums into the stub runtime; tests reject stale copies."""
from pathlib import Path
import hashlib

here = Path(__file__).resolve().parent
blocks = []
for name, file in [('CustomRoles', 'Roles/Core/CustomRoleManager.cs'), ('CustomWinner', 'main.cs')]:
    source = (here.parent.parent / file).read_text(encoding='utf-8-sig')
    start = source.index('public enum ' + name + '\n')
    end = source.index('}', start) + 1
    blocks.append(source[start:end])
digest = hashlib.sha256('\n'.join(blocks).encode()).hexdigest()
(here / 'GeneratedEnums.cs').write_text(
    '// Generated from main.cs by generate_enums.py; do not edit.\nnamespace TownOfHost {\n'
    + '\n'.join(blocks) + '\ninternal static class EnumFixture {public const string Hash="' + digest + '";}\n}\n', encoding='utf-8')
print('Generated actual CustomRoles and CustomWinner enum fixture.')
