using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace AzerothPocket;

// 多语言字符串表（默认英文，GitHub README 首页同样以英文为首选语言）。
// 语言选择依据：Azeroth Survivors (Aethus, wow.aethus.pl) 游戏内官方语言 en / zh-CN / pt-BR，
// 以及主要玩家社区：英语圈(Reddit/Discord)、中国(简体中文)、巴西(葡语)、波兰(作者母语)、日本(日文资料与玩家)。
static class I18n
{
    public static readonly string[] Codes = { "en", "zh-CN", "pt-BR", "pl", "ja" };
    public static readonly string[] Names = { "English", "简体中文", "Português (BR)", "Polski", "日本語" };
    public static readonly string[] Short = { "EN", "中文", "PT", "PL", "JA" };
    public static int Current = 0;

    static readonly Dictionary<string, string[]> Str = new Dictionary<string, string[]>
    {
        // 按 Codes 顺序：en, zh-CN, pt-BR, pl, ja
        { "title", new[] {
            "Azeroth Survivors · In-Game Pocket V1.1",
            "艾泽拉斯幸存者 · 局内助手 V1.1",
            "Azeroth Survivors · Auxiliar V1.1",
            "Azeroth Survivors · Pomocnik V1.1",
            "Azeroth Survivors · ゲーム内アシスタント V1.1" } },
        { "status_prefix", new[] { "Status: ", "状态：", "Status: ", "Status: ", "状態：" } },

        { "s_detecting", new[] { "Detecting…", "检测中…", "Detectando…", "Wykrywanie…", "検出中…" } },
        { "s_no_game", new[] {
            "Game not running. Start it and enter a run first.",
            "游戏未运行，请先启动并进入一局",
            "Jogo não está rodando. Inicie e entre em uma partida.",
            "Gra nie działa. Uruchom ją i wejdź do rozgrywki.",
            "ゲームが起動していません。起動して対局を開始してください。" } },
        { "s_no_game_wait", new[] {
            "Game not running (waiting)", "游戏未运行（等待启动）",
            "Jogo não está rodando (aguardando)", "Gra nie działa (oczekiwanie)",
            "ゲーム未起動（待機中）" } },
        { "s_no_game_short", new[] {
            "Game not running", "游戏未运行", "Jogo não está rodando", "Gra nie działa", "ゲーム未起動" } },
        { "s_game_closed", new[] {
            "Game closed (waiting to reopen)", "游戏已关闭（等待重开）",
            "Jogo fechado (aguardando reinício)", "Gra zamknięta (oczekiwanie)",
            "ゲームが終了しました（再起動待ち）" } },
        { "s_locating", new[] {
            "Locating… (scanning memory, a few seconds; UI stays responsive)",
            "定位中…（扫描内存，约几秒，界面仍可操作）",
            "Localizando… (lendo memória, alguns segundos; interface responsiva)",
            "Lokalizowanie… (skanowanie pamięci, kilka sekund; interfejs działa)",
            "基址を探索中…（メモリ走査、数秒。UIは操作可能）" } },
        { "s_open_fail", new[] {
            "Cannot open process (permission denied?)", "打开进程失败（权限不足？）",
            "Falha ao abrir o processo (permissão?)", "Nie można otworzyć procesu (brak uprawnień?)",
            "プロセスを開けません（権限不足？）" } },
        { "s_not_found", new[] {
            "Character not found. Enter a run and click Relocate.",
            "未找到角色，请进入对局后点「重新定位」",
            "Personagem não encontrado. Entre em uma partida e clique em Relocalizar.",
            "Nie znaleziono postaci. Wejdź do rozgrywki i kliknij «Zlokalizuj ponownie».",
            "キャラクターが見つかりません。対局に入って「再探索」を押してください。" } },
        { "s_ready", new[] {
            "Located. Edit values and click Apply.",
            "已定位，可直接改数值并写入",
            "Localizado. Edite os valores e aplique.",
            "Znaleziono. Zmień wartości i zastosuj.",
            "探索完了。数値を入力して書き込めます。" } },
        { "s_restart", new[] {
            "Game restart detected; relocates automatically on write.",
            "检测到游戏重开，点写入时会自动重新定位",
            "Reinício detectado; relocaliza automaticamente ao gravar.",
            "Wykryto restart gry; automatyczna relokalizacja przy zapisie.",
            "ゲームの再起動を検出しました。書き込み時に自動で再探索します。" } },
        { "s_relocating", new[] {
            "Address invalid; relocating before writing…",
            "地址失效，正在重新定位后写入…",
            "Endereço inválido; relocalizando antes de gravar…",
            "Adres nieprawidłowy; ponowna lokalizacja przed zapisem…",
            "アドレスが無効です。再探索してから書き込みます…" } },
        { "s_relocate_fail", new[] {
            "Locate failed: enter a run first, then click Apply.",
            "定位失败：请先进入对局，再点写入",
            "Falha ao localizar: entre em uma partida e clique em Aplicar.",
            "Lokalizacja nie powiodła się: wejdź do rozgrywki i kliknij Zastosuj.",
            "探索失敗：先に対局に入ってから書き込んでください。" } },
        { "s_relocated_writing", new[] {
            "Relocated, writing…", "已重新定位，正在写入…",
            "Relocalizado, gravando…", "Zlokalizowano ponownie, zapisywanie…",
            "再探索完了、書き込み中…" } },
        { "s_invalid_int", new[] {
            "{0}: enter an integer", "{0}：请输入整数", "{0}: digite um número inteiro",
            "{0}: wpisz liczbę całkowitą", "{0}：整数を入力してください" } },
        { "s_invalid_all", new[] {
            "All three fields must be valid integers", "三个框都需要是有效整数",
            "Os três campos devem ser números inteiros válidos", "Wszystkie trzy pola muszą zawierać poprawne liczby całkowite",
            "3つの入力欄すべてに有効な整数を入力してください" } },
        { "s_read_fail", new[] {
            "Cannot read process (permission denied?)", "无法读取进程（权限不足？）",
            "Falha ao ler o processo (permissão?)", "Nie można odczytać procesu (brak uprawnień?)",
            "プロセスを読み取れません（権限不足？）" } },
        { "s_write_handle_fail", new[] {
            "Cannot open write handle (permission denied?)", "无法打开写入句柄（权限不足？）",
            "Falha ao abrir acesso de escrita (permissão?)", "Nie można otworzyć uchwytu zapisu (brak uprawnień?)",
            "書き込みハンドルを開けません（権限不足？）" } },
        { "s_written_one", new[] {
            "Applied {0}", "已写入 {0}", "Aplicado {0}", "Zastosowano {0}", "{0} を書き込みました" } },
        { "s_written_one_fail", new[] {
            "Write failed (readback={0}); enter a run and retry",
            "写入未生效（回读={0}），请进对局后重试",
            "Falha ao gravar (leitura={0}); entre em uma partida e tente novamente",
            "Zapis nie powiódł się (odczyt={0}); wejdź do rozgrywki i spróbuj ponownie",
            "書き込み未確認（読み戻し={0}）。対局に入って再試行してください" } },
        { "s_written_all", new[] {
            "Applied all three", "已写入三项", "Os três aplicados", "Zastosowano wszystkie trzy", "3項目を書き込みました" } },
        { "s_written_all_fail", new[] {
            "Write failed (readback {0}/{1}/{2}); enter a run and retry",
            "写入未生效（回读 {0}/{1}/{2}），请进对局后重试",
            "Falha ao gravar (leitura {0}/{1}/{2}); entre em uma partida e tente novamente",
            "Zapis nie powiódł się (odczyt {0}/{1}/{2}); wejdź do rozgrywki i spróbuj ponownie",
            "書き込み未確認（読み戻し {0}/{1}/{2}）。対局に入って再試行してください" } },

        { "lbl_gold", new[] { "Gold", "金币", "Ouro", "Złoto", "ゴールド" } },
        { "lbl_reroll", new[] { "Reroll", "重抽", "Rerrolar", "Reroll", "リロール" } },
        { "lbl_banish", new[] { "Banish", "放逐", "Banir", "Wygnanie", "追放" } },
        { "btn_apply", new[] { "Apply Values", "写入数值", "Aplicar", "Zastosuj", "数値を書き込む" } },
        { "btn_relocate", new[] { "Relocate", "重新定位", "Relocalizar", "Zlokalizuj", "再探索" } },
        { "hint_row", new[] {
            "↵ Enter = write this field", "↵ 回车写入单项", "↵ Enter = gravar este campo",
            "↵ Enter = zapisz to pole", "↵ Enter = この項目のみ書き込み" } },
        { "cb_top", new[] {
            "Always on top (stay above fullscreen game)",
            "窗口置顶（全屏游戏时保持在上层）",
            "Sempre no topo (acima do jogo em tela cheia)",
            "Zawsze na wierzchu (nad grą w pełnym ekranie)",
            "常に最前面（全画面ゲームの上に表示）" } },
        { "info", new[] {
            "Enter writes one field, or click Apply Values for all three.\r\nIf a write does not take effect, open the skill/equipment choice screen and click Relocate, then write again.",
            "在任意输入框按回车写入单项，或点「写入数值」一次写三项。\r\n若写入未生效，请在技能/装备选择页点「重新定位」后再写入。",
            "Enter grava um campo, ou clique em Aplicar para gravar os três.\r\nSe não funcionar, abra a tela de escolha de habilidade/equipamento, clique em Relocalizar e grave novamente.",
            "Enter zapisuje jedno pole lub kliknij Zastosuj, by zapisać wszystkie trzy.\r\nJeśli zapis nie zadziała, otwórz ekran wyboru umiejętności/przedmiotu, kliknij Zlokalizuj ponownie i zapisz jeszcze raz.",
            "Enterで個別書き込み、「数値を書き込む」で3項目まとめて書き込み。\r\n反映されない場合はスキル／装備選択画面で「再探索」を押してから再度書き込んでください。" } },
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

    // 首次启动按系统 UI 语言自动匹配；未匹配到则默认英文；有保存文件则优先用保存值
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
        string ui = CultureInfo.CurrentUICulture.Name.ToLowerInvariant();
        if (ui.StartsWith("zh")) return 1;
        if (ui.StartsWith("pt")) return 2;
        if (ui.StartsWith("pl")) return 3;
        if (ui.StartsWith("ja")) return 4;
        return 0; // 默认英文
    }

    public static void Save(string dir, int idx)
    {
        try { File.WriteAllText(Path.Combine(dir, "lang.txt"), Codes[idx]); }
        catch { }
    }
}
