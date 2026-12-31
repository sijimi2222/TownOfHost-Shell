# ChatManager.cs の送る処理を、そのままテストへ写す。ChatManager.cs を変えた時に、このフォルダーで python -X utf8 generate_dispatch.py
import re
s = open('../../Modules/ChatManager.cs', encoding='utf-8-sig').read().replace('\r\n', '\n')
a = s.index('        // A missing private recipient must never')
b = s.index('        public static void OnDisconnectOrDeadPlayer(')
body = s[a:b]
body = body[:body.rindex('        }') + len('        }')]
open('GeneratedDispatch.cs', 'w', encoding='utf-8', newline='\n').write(
    'using System;using System.Linq;using System.Collections.Generic;using TownOfHost.Modules;namespace TownOfHost.Modules.ChatManager { public class ChatManager {\n' + body + '\n}}\n')
