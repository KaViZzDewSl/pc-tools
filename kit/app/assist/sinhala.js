// Sinhala for every problem the checks can find. Fixed sentences: instant, on any PC, the same every time.
// This file is the source; build.ps1 copies it to remote\.
'use strict';
const Sinhala = (() => {
  // what the check says, what it means in Sinhala, what to do. $1 is the first number or name in the English title.
  const L = [
    [/^(.+) is overloading the processor/, '$1 එක processor එක ඕනවට වඩා පාවිච්චි කරනවා.', '$1 එක වහලා ආයෙ open කරන්න. ආයෙත් එහෙම වුණොත් update කරන්න, නැත්නම් අයින් කරලා අලුතින් install කරන්න.'],
    [/^The processor is overloaded/, 'Processor එක පිරිලා වැඩ කරන්නේ.', 'Connect වෙලා Task Manager එකේ මොන app එකද කියලා බලන්න.'],
    [/^The processor is busy/, 'Processor එක දැන් ගොඩක් වැඩ කරනවා.', 'විනාඩි කීපයක් ඉන්න. එහෙම්මම තිබුණොත් වැඩිපුරම ගන්න app එක වහලා ආයෙ open කරන්න.'],
    [/^Memory filled up earlier/, 'අද කලින් වෙලාවක memory (RAM) එක පිරිලා තියෙනවා.', 'පාවිච්චි කරන්නේ නැති tabs සහ apps වහන්න.'],
    [/^Memory is (?:almost full \()?(\d+)%/, 'Memory (RAM) එකෙන් $1%ක් පිරිලා.', 'පාවිච්චි කරන්නේ නැති browser tabs සහ ලොකු apps වහන්න.'],
    [/^Drive C is almost full \((.+?) GB/, 'C drive එක පිරිලා, ඉතුරු GB $1යි.', 'තාවකාලික files අයින් කරන්න. ලොකු videos සහ පරණ downloads වෙන තැනකට ගන්න.'],
    [/^Drive C is getting full \((.+?) GB/, 'C drive එක පිරෙනවා, ඉතුරු GB $1යි.', 'තාවකාලික files අයින් කරන්න. Downloads එකේ ලොකු files බලන්න.'],
    [/^The disk is failing/, 'Disk එක නරක් වෙගෙන යනවා.', 'වැදගත් files අදම වෙන තැනකට copy කරගන්න. ඊට පස්සේ disk එක මාරු කරන්න ඕනේ.'],
    [/^(\d+) disk errors/, 'දවස් 14ක් ඇතුළත disk errors $1ක් ඇවිත්.', 'USB drive ගලවන්න කලින් "Safely Remove Hardware" කරන්න. USB පාවිච්චි කළේ නැත්නම් disk එක check කරන්න.'],
    [/^(\d+) apps start with Windows/, 'Windows එකත් එක්කම apps $1ක් open වෙනවා. ඒකයි පටන් ගන්න වෙලා යන්නේ.', 'එදිනෙදා ඕන නැති ඒවා off කරන්න. ඕන වෙලාවට Start menu එකෙන් open කරන්න පුළුවන්.'],
    [/^Not restarted for (\d+) days/, 'දවස් $1කින් restart කරලා නැහැ.', 'වැඩ save කරලා Start > Power > Restart කරන්න. Shut down කළාට ඒකම වෙන්නේ නැහැ.'],
    [/^Windows Update is turned off/, 'Windows Update off කරලා තියෙනවා.', 'ආයෙ on කරලා updates බලන්න.'],
    [/^Updates are waiting for a restart/, 'Updates ඉවර වෙන්න restart එකක් ඕනේ.', 'වැඩ save කරලා අද restart කරන්න.'],
    [/^(\d+) updates failed/, 'දවස් 14ක් ඇතුළත updates $1ක් fail වෙලා.', 'Windows Update එකේ Retry කරන්න. ආයෙත් බැරි වුණොත් Windows files repair කරන්න.'],
    [/^(\d+) devices? without a working driver/, 'Devices $1කට වැඩ කරන driver එකක් නැහැ.', 'Driver එක හොයලා install කරන්න.'],
    [/^Wi-Fi is turned off/, 'Windows එකේ Wi-Fi off වෙලා.', 'Button එකෙන් on කරන්න.'],
    [/^Not connected to a network/, 'මොනම network එකකටවත් connect වෙලා නැහැ.', 'Airplane mode off ද බලලා, taskbar එකෙන් office Wi-Fi එක තෝරන්න.'],
    [/router gave no address/, 'Connect වෙලා, ඒත් router එකෙන් address එකක් ලැබිලා නැහැ.', 'Button එකෙන් අලුත් connection එකක් ගන්න. ආයෙත් වුණොත් router එක restart කරන්න.'],
    [/^A proxy is turned on/, 'Proxy එකක් on කරලා තියෙනවා. ඒක නිසා websites open නොවෙන්න පුළුවන්.', 'IT එකෙන් දැම්ම එකක් නෙවෙයි නම් off කරන්න.'],
    [/^The Wi-Fi signal is weak/, 'Wi-Fi signal එක දුර්වලයි. Calls සහ meetings කැඩෙනවා.', 'Router එකට ළං වෙන්න, නැත්නම් cable එකක් ගහන්න.'],
    [/^Websites can't be found/, 'Internet එක තියෙනවා, ඒත් websites හොයාගන්න බැහැ (DNS).', 'Button එකෙන් save වෙච්ච addresses අයින් කරන්න. එහෙමත් බැරි නම් router එක restart කරන්න.'],
    [/^Connected, but no internet/, 'Connect වෙලා, ඒත් internet නැහැ.', 'ඒ Wi-Fi එකේ වෙන device එකක් බලන්න. ඒකෙත් නැත්නම් router එකේ අවුලක්.'],
    [/^Printing is turned off/, 'Print service එක off වෙලා.', 'Button එකෙන් on කරන්න.'],
    [/^(\d+) print jobs? stuck/, 'Print jobs $1ක් හිර වෙලා. ඒ නිසා පිටිපස්සේ ඒවත් එන්නේ නැහැ.', 'Printer එකේ කොළ තියෙනවද, on ද බලන්න. ඊට පස්සේ queue එක clear කරලා ආයෙ print කරන්න.'],
    [/^(.+) is offline/, '$1 printer එක offline.', 'Printer එක on ද, එකම network එකේ ද බලන්න. Off කරලා තත්පර 10කින් on කරන්න.'],
    [/^Windows Audio isn't running/, 'Windows sound service එක නැවතිලා. ඒ නිසා sound එකයි mic එකයි වැඩ කරන්නේ නැහැ.', 'Button එකෙන් on කරන්න.'],
    [/^(Microphone|Camera) access is turned off/, '$1 එකට apps වලට අවසර නැහැ.', 'Settings > Privacy & security එකෙන් $1 එක on කරන්න.'],
    [/^Virus protection is off/, 'Virus protection එක off.', 'දැන්ම on කරන්න.'],
    [/^Virus definitions are (\d+) days old/, 'Virus protection එක update වෙලා දවස් $1ක් වෙනවා.', 'Button එකෙන් update කරන්න. Internet ඕනේ.'],
    [/^A threat needs attention/, 'Virus එකක් හම්බුණා, ඒක අයින් කරන්න ඕනේ.', 'Windows Security open කරලා Remove කරන්න. මොකක්ද download කළේ කියලා IT එකට කියන්න.'],
    [/^The firewall is off/, 'Firewall එක off.', 'Button එකෙන් on කරන්න.'],
    [/^Blue screen (\d+) time/, 'දවස් 30ක් ඇතුළත blue screen එක $1 පාරක් ඇවිත්. ගොඩක් වෙලාවට driver එකක් නිසා.', 'Drivers update කරන්න. ඊට පස්සේ Windows files repair කරන්න. ආයෙත් ආවොත් memory එක test කරන්න.'],
    [/^Turned off without shutting down, (\d+) times/, 'දවස් 14ක් ඇතුළත $1 පාරක් හදිසියේම off වෙලා.', 'Battery එක ඉවර වෙන්න කලින් charge කරන්න. Plug කරලා තියෙද්දිත් වෙනවා නම් charger එකයි fan එකයි බලන්න.'],
    [/^(.+) crashed (\d+) times/, '$1 එක මේ සතියේ $2 පාරක් crash වෙලා.', 'ඒක update කරන්න, නැත්නම් අයින් කරලා ආයෙ install කරන්න.'],
    [/^(.+) keeps crashing/, '$1 එක දිගටම crash වෙනවා.', 'ඒක update කරන්න, නැත්නම් අයින් කරලා ආයෙ install කරන්න.'],
    [/^Power saver is on/, 'Power saver on කරලා. ඒකයි PC එක හෙමින් වැඩ කරන්නේ.', 'සාමාන්‍ය වැඩට Balanced දාන්න.'],
    [/^The battery is worn \((\d+)%/, 'Battery එක පරණයි. අලුත් කාලේ වගේ $1%ක් විතරයි charge තියෙන්නේ.', 'Charger එක ළඟ තියාගන්න. අලුත් battery එකක් ගැන IT එකෙන් අහන්න.'],
    [/^The time zone is (.+)/, 'Time zone එක $1 වෙලා තියෙනවා.', 'Settings > Time & language > Date & time එකෙන් Sri Lanka දාන්න.'],
    [/^The clock is wrong by (.+) minutes/, 'PC එකේ වෙලාව විනාඩි $1ක් වැරදියි. ඒ නිසා websites සහ login වැඩ කරන්නේ නැහැ.', 'Button එකෙන් වෙලාව හදන්න.'],
    [/^Running well/, 'PC එක හොඳට වැඩ කරනවා. ප්‍රශ්නයක් හම්බුණේ නැහැ.', '']
  ];
  const fill = (s, m) => s.replace(/\$(\d)/g, (x, n) => m[n] || '');
  function of(title) { title = String(title || '').replace(/\u2019/g, "'"); for (const [re, a, b] of L) { const m = re.exec(title); if (m) return { what: fill(a, m), todo: fill(b, m) }; } return null; }
  const STEPS = {   // nothing was found: what to try
    slow: 'PC එක restart කරන්න. පාවිච්චි කරන්නේ නැති browser tabs වහන්න.', printer: 'Printer එක on ද, කොළ තියෙනවද, error එකක් පේනවද බලන්න. PC එකයි printer එකයි එකම network එකේ ද බලන්න.', mic: 'Zoom එකේ හරි Teams එකේ හරි Audio settings වලින් හරි microphone එක තෝරන්න. Headset එක ගලවලා ආයෙ ගහන්න.',
    sound: 'Taskbar එකේ speaker එක click කරලා හරි output එක තෝරන්න. Headset එක ගලවලා ආයෙ ගහන්න.', camera: 'Camera එකේ වහන slide එකක් හරි key එකක් හරි තියෙනවද බලන්න. Camera එක පාවිච්චි කරන අනිත් apps වහන්න.', network: 'Wi-Fi off කරලා on කරන්න. වෙන website එකක් බලන්න.', storage: 'Recycle Bin එක හිස් කරන්න. Downloads එකේ ලොකු files බලන්න.',
    battery: 'Laptop එක කොට්ටයක් හරි ඇඳක් හරි උඩ තියන්න එපා. වෙන charger එකක් හරි plug එකක් හරි try කරන්න.', bluetooth: 'Bluetooth off කරලා on කරන්න. Device එක අයින් කරලා ආයෙ pair කරන්න.', display: 'Windows + P ඔබලා Extend තෝරන්න. Cable එකේ දෙපැත්තම හරියට ගහලා ද බලන්න.', usb: 'Company PCs වල USB drives වහලා තියෙන්නේ. IT එකට කියන්න. Mouse එකක් හරි keyboard එකක් හරි නම් වෙන port එකකට ගහන්න.',
    keyboard: 'වෙන USB port එකකට ගහන්න, නැත්නම් battery මාරු කරන්න. අකුරු වෙනුවට ඉලක්කම් එනවා නම් Num Lock ඔබන්න.', email: 'Browser එකෙන් mail එක open කරලා බලන්න. එතන තියෙනවා නම් app එක වහලා ආයෙ open කරන්න. Spam එකත් බලන්න.', password: 'Caps Lock සහ keyboard language එක බලන්න. Password අමතක නම් IT එකට විතරයි reset කරන්න පුළුවන්. Password එක කාටවත් message කරන්න එපා.',
    files: 'Recycle Bin එක බලන්න. Windows + E ඔබලා නමෙන් හොයන්න. හම්බෙනකම් අලුත් files save කරන්න එපා.', crash: 'ඒ app එක update කරන්න. ආයෙත් වුණොත් PC එක restart කරලා බලන්න.', updates: 'Settings > Windows Update > Check for updates කරන්න.', security: 'IT එක බලනකම් මේ PC එකේ passwords type කරන්න එපා. Windows Security එකෙන් full scan එකක් දාන්න.', time: 'Settings > Time & language > Date & time > Sync now කරන්න.', drivers: 'Drivers page එකෙන් අලුත් ඒවා බලන්න.'
  };
  // Singlish and Sinhala both get Sinhala answers
  const WORDS = /\b(eka|ekaka|eke|ekata|eken|wenne|wenawa|wena|wela|wage|mage|mata|mama|oya|mokada|mokak|mokadda|monawada|kohomada|kiyala|karanna|karana|karala|karanne|yanawa|enawa|enne|yanne|nehe|naha|nane|thiyenawa|thiyanawa|tiyenawa|tiyenne|thiyenne|penne|balanna|hadanna|kiyanna|puluwan|puluwanda|ganna|meka|oka|slow ai|ai me|ayi|hemin|hira|sadde|wada|weda|aulak|awulak|ekak|dan|passe|issella)\b/i;
  const speaks = s => /[\u0D80-\u0DFF]/.test(s) || WORDS.test(s);
  return { of, STEPS, speaks, LIST: L };
})();
if (typeof module !== 'undefined') module.exports = Sinhala;
