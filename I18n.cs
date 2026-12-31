using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace AzerothPocket;

// 多语言字符串表。
// 语言选择依据：Azeroth Survivors (Aethus, wow.aethus.pl) 游戏内官方语言 en / zh-CN / pt-BR，
// 以及主要玩家社区：中国(简体/繁体中文)、英语圈(Reddit/Discord)、巴西(葡语)、波兰(作者母语)、日本(日文资料与玩家)。
static class I18n
{
    public static readonly string[] Codes = { "zh-CN", "zh-TW", "en", "pt-BR", "pl", "ja" };
    public static readonly string[] Names = { "简体中文", "繁體中文", "English", "Português (BR)", "Polski", "日本語" };
    public static readonly string[] Short = { "中文", "繁中", "EN", "PT", "PL", "JA" };
    public static int Current = 0;
    public static bool SuppressSave = false; // 自检/布局检查期间禁止写 lang.txt

    static readonly Dictionary<string, string[]> Str = new Dictionary<string, string[]>
    {
        // 按 Codes 顺序：zh-CN, zh-TW, en, pt-BR, pl, ja
        { "title", new[] { "艾泽拉斯幸存者 · 助手 V1.1.A", "艾澤拉斯倖存者 · 助手 V1.1.A", "Azeroth Survivors · Pocket V1.1.A", "Azeroth Survivors · Auxiliar V1.1.A", "Azeroth Survivors · Pomocnik V1.1.A", "Azeroth Survivors · アシスタント V1.1.A" } },
        { "status_prefix", new[] { "状态：", "狀態：", "Status: ", "Status: ", "Status: ", "状態：" } },
        { "tip", new[] {
            "如助手失效，请在进入对局后升级选择技能卡时重新定位。",
            "如助手失效，請在進入對局後升級選擇技能卡時重新定位。",
            "If it stops working, click Relocate on a level-up card screen.",
            "Se parar de funcionar, clique em Relocalizar ao escolher um cartão.",
            "Jeśli przestanie działać, kliknij Zlokalizuj przy wyborze karty.",
            "効かなくなったら、レベルアップのカード選択時に再探索してください。" } },

        { "s_detecting", new[] { "检测中…", "偵測中…", "Detecting…", "Detectando…", "Wykrywanie…", "検出中…" } },
        { "s_no_game", new[] { "游戏未运行，请先启动并进入一局", "遊戲未執行，請先啟動並進入一局", "Game not running. Start it and enter a run first.", "Jogo não está rodando. Inicie e entre em uma partida.", "Gra nie działa. Uruchom ją i wejdź do rozgrywki.", "ゲームが起動していません。起動して対局を開始してください。" } },
        { "s_no_game_wait", new[] { "游戏未运行（等待启动）", "遊戲未執行（等待啟動）", "Game not running (waiting)", "Jogo não está rodando (aguardando)", "Gra nie działa (oczekiwanie)", "ゲーム未起動（待機中）" } },
        { "s_game_closed", new[] { "游戏已关闭（等待重开）", "遊戲已關閉（等待重開）", "Game closed (waiting to reopen)", "Jogo fechado (aguardando reinício)", "Gra zamknięta (oczekiwanie)", "ゲームが終了しました（再起動待ち）" } },
        { "s_locating", new[] { "定位中…（扫描内存，约几秒，界面仍可操作）", "定位中…（掃描記憶體，約幾秒，介面仍可操作）", "Locating… (scanning memory, a few seconds; UI stays responsive)", "Localizando… (lendo memória, alguns segundos; interface responsiva)", "Lokalizowanie… (skanowanie pamięci, kilka sekund; interfejs działa)", "基址を探索中…（メモリ走査、数秒。UIは操作可能）" } },
        { "s_open_fail", new[] { "打开进程失败（权限不足？）", "開啟處理程序失敗（權限不足？）", "Cannot open process (permission denied?)", "Falha ao abrir o processo (permissão?)", "Nie można otworzyć procesu (brak uprawnień?)", "プロセスを開けません（権限不足？）" } },
        { "s_not_found", new[] { "未找到角色，请进入对局后点「重新定位」", "找不到角色，請進入對局後點「重新定位」", "Character not found. Enter a run and click Relocate.", "Personagem não encontrado. Entre em uma partida e clique em Relocalizar.", "Nie znaleziono postaci. Wejdź do rozgrywki i kliknij «Zlokalizuj ponownie».", "キャラクターが見つかりません。対局に入って「再探索」を押してください。" } },
        { "s_ready", new[] { "已定位，勾选下方开关即生效", "已定位，勾選下方開關即生效", "Located. Check a switch below to activate.", "Localizado. Marque uma chave abaixo para ativar.", "Znaleziono. Zaznacz przełącznik poniżej, aby aktywować.", "探索完了。下のスイッチをONにすると有効になります。" } },
        { "s_restart", new[] { "检测到游戏重开，将自动重新定位", "偵測到遊戲重開，將自動重新定位", "Game restart detected; will relocate automatically.", "Reinício detectado; relocalização automática.", "Wykryto restart gry; automatyczna relokalizacja.", "ゲームの再起動を検出しました。自動で再探索します。" } },
        { "s_relocating", new[] { "地址失效，正在重新定位…", "位址失效，正在重新定位…", "Address invalid; relocating…", "Endereço inválido; relocalizando…", "Adres nieprawidłowy; ponowna lokalizacja…", "アドレスが無効です。再探索中…" } },
        { "s_relocate_fail", new[] { "定位失败：请先进入对局，再点「重新定位」", "定位失敗：請先進入對局，再點「重新定位」", "Locate failed: enter a run first, then click Relocate.", "Falha ao localizar: entre em uma partida e clique em Relocalizar.", "Lokalizacja nie powiodła się: wejdź do rozgrywki i kliknij Zlokalizuj.", "探索失敗：先に対局に入ってから「再探索」を押してください。" } },
        { "s_read_fail", new[] { "无法读取进程（权限不足？）", "無法讀取處理程序（權限不足？）", "Cannot read process (permission denied?)", "Falha ao ler o processo (permissão?)", "Nie można odczytać procesu (brak uprawnień?)", "プロセスを読み取れません（権限不足？）" } },
        { "s_write_handle_fail", new[] { "无法打开写入句柄（权限不足？）", "無法開啟寫入控制碼（權限不足？）", "Cannot open write handle (permission denied?)", "Falha ao abrir acesso de escrita (permissão?)", "Nie można otworzyć uchwytu zapisu (brak uprawnień?)", "書き込みハンドルを開けません（権限不足？）" } },

        { "lbl_inf_gold", new[] { "无限金币", "無限金幣", "Infinite Gold", "Ouro Infinito", "Nieskończone Złoto", "無限ゴールド" } },
        { "lbl_inf_reroll", new[] { "无限重抽", "無限重抽", "Infinite Reroll", "Rerrolar Infinito", "Nieskończony Reroll", "無限リロール" } },
        { "lbl_inf_banish", new[] { "无限放逐", "無限放逐", "Infinite Banish", "Banir Infinito", "Nieskończone Wygnanie", "無限追放" } },
        { "btn_relocate", new[] { "重新定位", "重新定位", "Relocate", "Relocalizar", "Zlokalizuj", "再探索" } },

        { "sec_cont", new[] { "── 功能开关（打开持续写入，关闭停止）──", "── 功能開關（開啟持續寫入，關閉停止）──", "── Switches (On = keep writing, Off = stop) ──", "── Interruptores (Ligado = grava, Desligado = para) ──", "── Przełączniki (Włącz = zapis, Wyłącz = stop) ──", "── 機能スイッチ（ONで継続書き込み／OFFで停止）──" } },
        { "lbl_hp", new[] { "HP 10亿", "HP 10億", "HP 1B", "HP 1 bi", "HP 1 mld", "HP 10億" } },
        { "lbl_luck", new[] { "幸运预设", "幸運預設", "Luck", "Sorte", "Szczęście", "幸運" } },
        { "lbl_dmg", new[] { "伤害倍率", "傷害倍率", "Damage", "Dano", "Obrażenia", "ダメージ" } },
        { "lbl_cdr", new[] { "技能冷却", "技能冷卻", "Cooldown", "Recarga", "Odnowienie", "クールダウン" } },
        { "lbl_interval", new[] { "写入间隔", "寫入間隔", "Interval", "Intervalo", "Odstęp", "書き込み間隔" } },
        { "cb_cont", new[] { "开启", "開啟", "On", "Ativar", "Włącz", "有効" } },
        { "cb_top", new[] { "窗口置顶（全屏游戏时保持在上层）", "視窗置頂（全螢幕遊戲時保持在上層）", "Always on top (stay above fullscreen game)", "Sempre no topo (acima do jogo em tela cheia)", "Zawsze na wierzchu (nad grą w pełnym ekranie)", "常に最前面（全画面ゲームの上に表示）" } },

        // 幸运预设：100% / 1000% / 10000%
        { "luck_0", new[] { "100%", "100%", "100%", "100%", "100%", "100%" } },
        { "luck_1", new[] { "1000%", "1000%", "1000%", "1000%", "1000%", "1000%" } },
        { "luck_2", new[] { "10000%", "10000%", "10000%", "10000%", "10000%", "10000%" } },

        // 伤害倍率预设：百倍 / 万倍 / 亿倍 / 万亿倍
        { "dmg_0", new[] { "百倍", "百倍", "×100", "×100", "×100", "100倍" } },
        { "dmg_1", new[] { "万倍", "萬倍", "×10K", "×10 mil", "×10 tys.", "1万倍" } },
        { "dmg_2", new[] { "亿倍", "億倍", "×100M", "×100 mi", "×100 mln", "1億倍" } },
        { "dmg_3", new[] { "万亿倍", "萬億倍", "×1T", "×1 tri", "×1 bln", "1兆倍" } },

        // 冷却档位：相对启用瞬间自然 CD 的缩减比例（-20% / -40% / -60% / -80% / MAX 无冷却）
        { "cdr_0", new[] { "-20%", "-20%", "-20%", "-20%", "-20%", "-20%" } },
        { "cdr_1", new[] { "-40%", "-40%", "-40%", "-40%", "-40%", "-40%" } },
        { "cdr_2", new[] { "-60%", "-60%", "-60%", "-60%", "-60%", "-60%" } },
        { "cdr_3", new[] { "-80%", "-80%", "-80%", "-80%", "-80%", "-80%" } },
        { "cdr_4", new[] { "MAX", "MAX", "MAX", "MAX", "MAX", "MAX" } },

        { "wstate_off", new[] { "持续写入：全部关闭", "持續寫入：全部關閉", "Continuous write: all off", "Gravação contínua: desativada", "Ciągły zapis: wyłączony", "継続書き込み：すべてOFF" } },
        { "wstate_on", new[] { "持续写入中：", "持續寫入中：", "Writing: ", "Gravando: ", "Zapis: ", "書き込み中：" } },
        { "p_gold", new[] { "金币", "金幣", "Gold", "Ouro", "Złoto", "ゴールド" } },
        { "p_reroll", new[] { "重抽", "重抽", "Reroll", "Rerrolar", "Reroll", "リロール" } },
        { "p_banish", new[] { "放逐", "放逐", "Banish", "Banir", "Wygnanie", "追放" } },
        { "p_hp", new[] { "HP", "HP", "HP", "HP", "HP", "HP" } },
        { "p_luck", new[] { "幸运", "幸運", "Luck", "Sorte", "Szczęście", "幸運" } },
        { "p_dmg", new[] { "伤害", "傷害", "Damage", "Dano", "Obrażenia", "ダメージ" } },
        { "p_cdr", new[] { "冷却", "冷卻", "Cooldown", "Recarga", "Odnowienie", "クールダウン" } },

        { "info", new[] { "注意：开启「HP / 幸运 / 伤害 / 技能冷却」开关会持续覆盖对应属性，相关装备加成（生命/幸运/伤害/减CD）将失效；关闭开关即恢复。", "注意：開啟「HP／幸運／傷害／技能冷卻」開關會持續覆蓋對應屬性，相關裝備加成（生命／幸運／傷害／減CD）將失效；關閉開關即恢復。", "Note: enabling HP / Luck / Damage / Cooldown continuously locks that stat; matching gear bonuses (HP / luck / damage / CDR) stop applying until switched off.", "Aviso: ativar HP / Sorte / Dano / Recarga trava o atributo continuamente; bônus de equipamentos (HP / sorte / dano / recarga) deixam de valer até desativar.", "Uwaga: włączenie HP / Szczęście / Obrażenia / Odnowienie blokuje daną cechę; bonusy ekwipunku (HP / szczęście / obrażenia / odnowienie) przestają działać do wyłączenia.", "注意：「HP／幸運／ダメージ／クールダウン」をONにすると該当値を継続上書きするため、装備の加算（HP／幸運／ダメージ／クールダウン）は無効になります。OFFで復帰します。" } },
    };

    public static string S(string key)
    {
        string[] arr;
        if (!Str.TryGetValue(key, out arr)) return key;
        int i = Current;
        if (i < 0 || i >= arr.Length) i = 0;
        return arr[i] ?? arr[0];
    }

    public static string S(string key, params object[] args)
    {
        try { return string.Format(CultureInfo.CurrentCulture, S(key), args); }
        catch { return S(key); }
    }

    // 有保存文件则优先用用户选择；首次启动按系统语言/区域选择
    public static int Detect(string dir)
    {
        try
        {
            string path = Path.Combine(dir, "lang.txt");
            if (File.Exists(path))
            {
                string code = File.ReadAllText(path).Trim();
                int idx = Array.IndexOf(Codes, code);
                if (idx >= 0) return idx;
            }
        }
        catch { }
        return DetectBySystem();
    }

    // 按系统 UI 语言 → 系统区域设置推断默认语言；未匹配一律简体中文，不误落日语
    public static int DetectBySystem()
    {
        foreach (var c in new[] { CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture })
        {
            string ui = (c?.Name ?? "").ToLowerInvariant();
            if (ui.StartsWith("zh")) return (ui.Contains("hant") || ui.Contains("tw") || ui.Contains("hk") || ui.Contains("mo")) ? 1 : 0;
            if (ui.StartsWith("pt")) return 3;
            if (ui.StartsWith("pl")) return 4;
            if (ui.StartsWith("ja")) return 5;
            if (ui.StartsWith("en")) return 2;
        }
        return 0;
    }

    public static void Save(string dir, int idx)
    {
        if (SuppressSave) return;
        try { File.WriteAllText(Path.Combine(dir, "lang.txt"), Codes[idx]); }
        catch { }
    }
}
