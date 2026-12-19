# -*- coding: utf-8 -*-
"""The mod's translations, one row per English text, every language side by side.

Edit here, then run  python tests/Generate-Translations.py  to write src/GK2Coop/CoopText.<lang>.cs,
and  python tests/Check-Translations.py  to check nothing is missing. German lives in its own
hand-kept file (CoopText.de.cs) and is not generated.

Language ids are the game's own (LLBase.CurrentLang). Placeholders {0} {1} must stay.
"""

LANGS = {
    # id: (method name, file suffix)
    'fr': ('AddFrench', 'fr'),
    'es': ('AddSpanish', 'es'),
    'pt-br': ('AddPortuguese', 'pt-br'),
    'pl': ('AddPolish', 'pl'),
    'ru': ('AddRussian', 'ru'),
    'tr': ('AddTurkish', 'tr'),
    'ja': ('AddJapanese', 'ja'),
    'zh_cn': ('AddChinese', 'zh_cn'),
    'ko': ('AddKorean', 'ko'),
}

T = {}

# Host setup must distinguish choosing a transport from opening the loaded world.


def row(english, fr, es, pt, pl, ru, tr, ja, zh, ko):
    T[english] = {'fr': fr, 'es': es, 'pt-br': pt, 'pl': pl, 'ru': ru, 'tr': tr, 'ja': ja, 'zh_cn': zh, 'ko': ko}

row("Enter a port from 1 to 65535.",
    "Entrez un port entre 1 et 65535.", "Introduce un puerto entre 1 y 65535.", "Insira uma porta de 1 a 65535.", "Wpisz port od 1 do 65535.", "Введите порт от 1 до 65535.", "1 ile 65535 arasında bir port girin.", "1から65535のポートを入力してください。", "请输入 1 到 65535 之间的端口。", "1에서 65535 사이의 포트를 입력하세요.")
row("Could not start hosting: {0}",
    "Impossible d'héberger : {0}", "No se pudo crear la partida: {0}", "Não foi possível hospedar: {0}", "Nie udało się uruchomić hosta: {0}", "Не удалось создать игру: {0}", "Ev sahipliği başlatılamadı: {0}", "ホストを開始できませんでした：{0}", "无法开始主持：{0}", "호스팅을 시작하지 못했습니다: {0}")
row("Host New Game",
    "Héberger une nouvelle partie", "Alojar una partida nueva", "Hospedar novo jogo", "Hostuj nową grę", "Создать новую игру", "Yeni oyun kur", "新しいゲームをホスト", "主持新游戏", "새 게임 호스팅")
row("Continue Hosted Game",
    "Reprendre la partie hébergée", "Continuar la partida alojada", "Continuar jogo hospedado", "Wznów hostowaną grę", "Продолжить свою сетевую игру", "Kurulan oyuna devam et", "ホストしたゲームを続ける", "继续上次主持的游戏", "호스팅한 게임 계속하기")
row("Host Saved Game",
    "Héberger une partie sauvegardée", "Alojar una partida guardada", "Hospedar jogo salvo", "Hostuj zapisaną grę", "Создать игру из сохранения", "Kayıtlı oyun kur", "セーブからホスト", "主持已保存的游戏", "저장된 게임 호스팅")
row("No hosted game to continue yet.",
    "Aucune partie hébergée à reprendre.", "Aún no hay una partida alojada que continuar.", "Ainda não há jogo hospedado para continuar.", "Brak hostowanej gry do wznowienia.", "Пока нет сетевой игры, которую можно продолжить.", "Henüz devam edilecek bir oyun yok.", "再開できるホスト済みのゲームがありません。", "暂无可继续的主持游戏。", "계속할 수 있는 호스팅 게임이 없습니다.")
row("No saved games available.",
    "Aucune partie sauvegardée disponible.", "No hay partidas guardadas disponibles.", "Nenhum jogo salvo disponível.", "Brak dostępnych zapisów gry.", "Нет доступных сохранений.", "Kullanılabilir kayıtlı oyun yok.", "利用できるセーブデータがありません。", "没有可用的存档。", "사용할 수 있는 저장된 게임이 없습니다.")
row("Could not load the selected saved game.",
    "Impossible de charger la partie sélectionnée.", "No se pudo cargar la partida seleccionada.", "Não foi possível carregar o jogo escolhido.", "Nie udało się wczytać wybranego zapisu.", "Не удалось загрузить выбранное сохранение.", "Seçilen oyun yüklenemedi.", "選択したセーブをロードできませんでした。", "无法加载所选存档。", "선택한 저장된 게임을 불러올 수 없습니다.")
row("Day {0} — {1}",
    "Jour {0} — {1}", "Día {0} — {1}", "Dia {0} — {1}", "Dzień {0} — {1}", "День {0} — {1}", "{0}. gün — {1}", "{0}日目 — {1}", "第 {0} 天 — {1}", "{0}일 차 — {1}")
row("Friends can join after your world has loaded.",
    "Vos amis pourront rejoindre une fois votre monde chargé.", "Tus amigos podrán unirse cuando se cargue tu mundo.", "Amigos podem entrar depois que seu mundo carregar.", "Znajomi mogą dołączyć po wczytaniu świata.", "Друзья смогут присоединиться после загрузки мира.", "Dünyanız yüklendikten sonra arkadaşlarınız katılabilir.", "ワールドのロードが完了すると、フレンドが参加できます。", "世界加载完毕后，好友即可加入。", "월드가 로드되면 친구가 참가할 수 있습니다.")
row("Starting the host…",
    "Démarrage de l'hébergement…", "Iniciando la partida…", "Iniciando hospedagem…", "Uruchamianie hosta…", "Запуск хоста…", "Ev sahipliği başlatılıyor…", "ホストを開始中…", "正在启动主持…", "호스팅 시작 중…")
row("Hosting on Steam. Friends can now join.",
    "Partie hébergée sur Steam. Vos amis peuvent rejoindre.", "Partida creada en Steam. Tus amigos ya pueden unirse.", "Hospedando no Steam. Amigos já podem entrar.", "Host działa przez Steam. Znajomi mogą dołączyć.", "Игра создана через Steam. Друзья могут присоединиться.", "Steam üzerinden ev sahipliği yapılıyor. Arkadaşlarınız katılabilir.", "Steamでホスト中です。フレンドが参加できます。", "正在通过 Steam 主持。好友现在可以加入。", "Steam에서 호스팅 중입니다. 친구가 참가할 수 있습니다.")
row("Hosting on port {0}. Friends can now join.",
    "Partie hébergée sur le port {0}. Vos amis peuvent rejoindre.", "Partida creada en el puerto {0}. Tus amigos ya pueden unirse.", "Hospedando na porta {0}. Amigos já podem entrar.", "Host działa na porcie {0}. Znajomi mogą dołączyć.", "Игра создана на порту {0}. Друзья могут присоединиться.", "{0} portunda ev sahipliği yapılıyor. Arkadaşlarınız katılabilir.", "ポート{0}でホスト中です。フレンドが参加できます。", "正在端口 {0} 上主持。好友现在可以加入。", "포트 {0}에서 호스팅 중입니다. 친구가 참가할 수 있습니다.")


# ---------------------------------------------------------------- main menu and the co-op window
row("Creating the first save so friends can join…",
    "Création de la première sauvegarde pour permettre à vos amis de rejoindre…", "Creando el primer guardado para que tus amigos puedan unirse…", "Criando o primeiro save para os amigos entrarem…", "Tworzenie pierwszego zapisu, aby znajomi mogli dołączyć…", "Создание первого сохранения для подключения друзей…", "Arkadaşlarınızın katılması için ilk kayıt oluşturuluyor…", "フレンドが参加できるよう、最初のセーブを作成中…", "正在创建首次存档，以便好友加入…", "친구가 참가할 수 있도록 첫 저장 생성 중…")
row("The first host save failed. Check free disk space and save-folder permissions, then try hosting again.",
    "La première sauvegarde a échoué. Vérifiez l'espace disque et les autorisations du dossier, puis réessayez d'héberger.", "Falló el primer guardado del anfitrión. Comprueba el espacio libre y los permisos de la carpeta y vuelve a crear la partida.", "O primeiro save do anfitrião falhou. Verifique o espaço em disco e as permissões da pasta e tente hospedar novamente.", "Pierwszy zapis hosta nie powiódł się. Sprawdź miejsce na dysku i uprawnienia folderu, a potem spróbuj ponownie.", "Не удалось создать первое сохранение. Проверьте место на диске и права на папку сохранений, затем повторите запуск хоста.", "İlk ev sahibi kaydı başarısız oldu. Disk alanını ve kayıt klasörü izinlerini kontrol edip tekrar deneyin.", "ホストの最初のセーブに失敗しました。ディスクの空き容量と保存先の権限を確認し、再度ホストしてください。", "首次主持存档失败。请检查磁盘空间和存档文件夹权限，然后重试主持。", "호스트의 첫 저장에 실패했습니다. 디스크 여유 공간과 저장 폴더 권한을 확인한 후 다시 호스팅하세요.")
row("Co-op",
    "Coop", "Cooperativo", "Co-op", "Co-op", "Кооператив", "Ortak oyun", "協力プレイ", "联机合作", "협동")
row("Version {0}",
    "Version {0}", "Versión {0}", "Versão {0}", "Wersja {0}", "Версия {0}", "Sürüm {0}", "バージョン {0}", "版本 {0}", "버전 {0}")
row("Play in one world together. One player hosts, the others join.",
    "Jouez ensemble dans un seul monde. L'un héberge, les autres rejoignent.",
    "Jugad juntos en un mismo mundo. Uno crea la partida y los demás se unen.",
    "Joguem juntos no mesmo mundo. Um hospeda, os outros entram.",
    "Grajcie razem w jednym świecie. Jedna osoba zakłada grę, reszta dołącza.",
    "Играйте вместе в одном мире. Один создаёт игру, остальные присоединяются.",
    "Aynı dünyada birlikte oynayın. Biri oyunu kurar, diğerleri katılır.",
    "ひとつの世界で一緒に遊びましょう。1人がホストし、ほかの人が参加します。",
    "在同一个世界里一起玩。一人创建游戏，其他人加入。",
    "한 세계에서 함께 플레이하세요. 한 명이 호스트하고 나머지가 참가합니다.")
row("Host a game",
    "Héberger une partie", "Crear partida", "Hospedar partida", "Załóż grę", "Создать игру", "Oyun kur",
    "ゲームをホスト", "创建游戏", "게임 호스트")
row("Join a game",
    "Rejoindre une partie", "Unirse a una partida", "Entrar em uma partida", "Dołącz do gry", "Присоединиться к игре", "Oyuna katıl",
    "ゲームに参加", "加入游戏", "게임 참가")
row("Cancel",
    "Annuler", "Cancelar", "Cancelar", "Anuluj", "Отмена", "İptal", "キャンセル", "取消", "취소")
row("Co-op is off. Your next game is single player.",
    "La coop est désactivée. Ta prochaine partie sera en solo.",
    "El cooperativo está desactivado. Tu próxima partida será individual.",
    "O co-op está desligado. Sua próxima partida será solo.",
    "Co-op wyłączony. Następna gra będzie jednoosobowa.",
    "Кооператив выключен. Следующая игра будет одиночной.",
    "Ortak oyun kapalı. Sonraki oyunun tek oyunculu olacak.",
    "協力プレイはオフです。次のゲームはシングルプレイになります。",
    "联机合作已关闭。下一局将是单人游戏。",
    "협동이 꺼졌습니다. 다음 게임은 싱글 플레이입니다.")
row("Your next game is hosted on Steam.",
    "Ta prochaine partie sera hébergée sur Steam.",
    "Tu próxima partida se creará en Steam.",
    "Sua próxima partida será hospedada na Steam.",
    "Następna gra zostanie założona przez Steam.",
    "Следующая игра будет создана через Steam.",
    "Sonraki oyunun Steam üzerinden kurulacak.",
    "次のゲームはSteamでホストします。",
    "下一局将通过 Steam 创建。",
    "다음 게임은 Steam으로 호스트합니다.")
row("Your next game is hosted on port {0}.",
    "Ta prochaine partie sera hébergée sur le port {0}.",
    "Tu próxima partida se creará en el puerto {0}.",
    "Sua próxima partida será hospedada na porta {0}.",
    "Następna gra zostanie założona na porcie {0}.",
    "Следующая игра будет создана на порту {0}.",
    "Sonraki oyunun {0} portunda kurulacak.",
    "次のゲームはポート{0}でホストします。",
    "下一局将在端口 {0} 上创建。",
    "다음 게임은 포트 {0}에서 호스트합니다.")
row("Your next game joins a Steam friend.",
    "Ta prochaine partie rejoindra un ami Steam.",
    "En tu próxima partida te unirás a un amigo de Steam.",
    "Na próxima partida você entra na de um amigo da Steam.",
    "W następnej grze dołączysz do znajomego ze Steam.",
    "В следующей игре ты присоединишься к другу из Steam.",
    "Sonraki oyununda bir Steam arkadaşına katılacaksın.",
    "次のゲームではSteamのフレンドに参加します。",
    "下一局将加入一位 Steam 好友。",
    "다음 게임에서는 Steam 친구에게 참가합니다.")
row("Your next game joins {0}.",
    "Ta prochaine partie rejoindra {0}.",
    "En tu próxima partida te unirás a {0}.",
    "Na próxima partida você entra em {0}.",
    "W następnej grze dołączysz do {0}.",
    "В следующей игре ты присоединишься к {0}.",
    "Sonraki oyununda {0} adresine katılacaksın.",
    "次のゲームでは{0}に参加します。",
    "下一局将加入 {0}。",
    "다음 게임에서는 {0}에 참가합니다.")
row("Your name",
    "Ton nom", "Tu nombre", "Seu nome", "Twoje imię", "Твоё имя", "Adın", "名前", "你的名字", "이름")
row("Max Players:", "Joueurs max. :", "Máx. jugadores:", "Máx. de jogadores:", "Limit graczy:", "Макс. игроков:", "Azami oyuncu:", "最大人数：", "最多玩家：", "최대 인원:")
row("Host:", "Héberger :", "Crear:", "Hospedar:", "Hostowanie:", "Хостинг:", "Kur:", "ホスト：", "创建：", "호스트:")
row("Steam", *(["Steam"] * 9))
row("LAN", "LAN", "LAN", "LAN", "LAN", "LAN", "LAN", "LAN", "局域网", "LAN")
row("Enabled", "Activé", "Activado", "Ativado", "Włączone", "Включено", "Etkin", "有効", "启用", "켜짐")
row("Disabled", "Désactivé", "Desactivado", "Desativado", "Wyłączone", "Выключено", "Devre dışı", "無効", "禁用", "꺼짐")
row("Who can advance the story?", "Qui peut faire avancer l'histoire ?", "¿Quién puede avanzar la historia?", "Quem pode avançar a história?", "Kto może rozwijać fabułę?", "Кто может продвигать сюжет?", "Hikâyeyi kim ilerletebilir?", "物語を進められるのは？", "谁可以推进剧情？", "누가 이야기 진행을 할 수 있나요?")
row("Anyone", "Tout le monde", "Cualquiera", "Qualquer um", "Każdy", "Любой игрок", "Herkes", "誰でも", "任何人", "누구나")
row("Leader Only", "Chef uniquement", "Solo el líder", "Apenas o líder", "Tylko lider", "Только лидер", "Yalnızca lider", "リーダーのみ", "仅队长", "리더만")
row("Friends join from their Steam friends list or through an invite.",
    "Tes amis rejoignent depuis leur liste d'amis Steam ou via une invitation.",
    "Tus amigos se unen desde su lista de amigos de Steam o con una invitación.",
    "Seus amigos entram pela lista de amigos da Steam ou por um convite.",
    "Znajomi dołączają z listy znajomych Steam albo przez zaproszenie.",
    "Друзья присоединяются через список друзей Steam или по приглашению.",
    "Arkadaşların Steam arkadaş listesinden ya da bir davetle katılır.",
    "フレンドはSteamのフレンドリストか招待から参加します。",
    "好友可以从 Steam 好友列表或邀请中加入。",
    "친구는 Steam 친구 목록이나 초대로 참가합니다.")
row("Copy",
    "Copier", "Copiar", "Copiar", "Kopiuj", "Копировать", "Kopyala", "コピー", "复制", "복사")
row("Address copied.",
    "Adresse copiée.", "Dirección copiada.", "Endereço copiado.", "Adres skopiowany.", "Адрес скопирован.", "Adres kopyalandı.",
    "アドレスをコピーしました。", "地址已复制。", "주소를 복사했습니다.")
row("Home network",
    "Réseau local", "Red local", "Rede local", "Sieć domowa", "Домашняя сеть", "Ev ağı", "ホームネットワーク", "局域网", "홈 네트워크")
row("No usable address found.",
    "Aucune adresse utilisable.", "No hay ninguna dirección utilizable.", "Nenhum endereço utilizável.", "Brak adresu, którego można użyć.",
    "Подходящий адрес не найден.", "Kullanılabilir adres bulunamadı.", "使えるアドレスが見つかりません。", "没有可用的地址。", "사용할 수 있는 주소가 없습니다.")
row("Friends hosting now",
    "Amis qui hébergent", "Amigos con partida abierta", "Amigos hospedando agora", "Znajomi z otwartą grą", "Друзья, создавшие игру",
    "Şu an oyun kuran arkadaşlar", "ホスト中のフレンド", "正在开房的好友", "호스트 중인 친구")
row("None right now. You can also accept an invite in Steam.",
    "Personne pour l'instant. Tu peux aussi accepter une invitation dans Steam.",
    "Nadie por ahora. También puedes aceptar una invitación en Steam.",
    "Ninguém no momento. Você também pode aceitar um convite na Steam.",
    "Na razie nikt. Możesz też przyjąć zaproszenie na Steamie.",
    "Пока никого. Можно также принять приглашение в Steam.",
    "Şu an kimse yok. Steam'de bir daveti de kabul edebilirsin.",
    "今はいません。Steamで招待を受けることもできます。",
    "暂时没有。你也可以在 Steam 中接受邀请。",
    "지금은 없습니다. Steam에서 초대를 수락할 수도 있습니다.")
row("Join",
    "Rejoindre", "Unirse", "Entrar", "Dołącz", "Присоединиться", "Katıl", "参加", "加入", "참가")
row("Join by LAN",
    "Rejoindre en LAN", "Unirse por LAN", "Entrar via LAN", "Dołącz przez LAN", "Присоединиться по LAN", "LAN üzerinden katıl",
    "LANで参加", "通过局域网加入", "LAN으로 참가")
row("IP Address:",
    "Adresse IP :", "Dirección IP:", "Endereço IP:", "Adres IP:", "IP-адрес:", "IP adresi:", "IPアドレス：", "IP 地址：", "IP 주소:")
row("Enter the host's address first.",
    "Entre d'abord l'adresse de l'hôte.", "Primero escribe la dirección del anfitrión.", "Digite primeiro o endereço do anfitrião.",
    "Najpierw wpisz adres gospodarza.", "Сначала введи адрес хоста.", "Önce kurucunun adresini gir.",
    "先にホストのアドレスを入力してください。", "请先输入房主的地址。", "먼저 호스트의 주소를 입력하세요.")
row("You play in a copy of the host's world. Your own saves are not touched.",
    "Tu joues dans une copie du monde de l'hôte. Tes propres sauvegardes ne sont pas touchées.",
    "Juegas en una copia del mundo del anfitrión. Tus partidas guardadas no se tocan.",
    "Você joga em uma cópia do mundo do anfitrião. Seus próprios saves não são alterados.",
    "Grasz w kopii świata gospodarza. Twoje własne zapisy pozostają nietknięte.",
    "Ты играешь в копии мира хоста. Твои собственные сохранения не затрагиваются.",
    "Kurucunun dünyasının bir kopyasında oynarsın. Kendi kayıtlarına dokunulmaz.",
    "ホストの世界のコピーで遊びます。自分のセーブデータはそのままです。",
    "你会在房主世界的副本中游玩。你自己的存档不会被改动。",
    "호스트 세계의 사본에서 플레이합니다. 내 저장 파일은 그대로입니다.")
row("Watch {0}'s scene",
    "Regarder la scène de {0}", "Ver la escena de {0}", "Assistir à cena de {0}", "Obejrzyj scenę: {0}", "Смотреть сцену: {0}", "{0} adlı oyuncunun sahnesini izle", "{0}のシーンを見る", "观看 {0} 的剧情", "{0} 님의 장면 보기")
row("Messages", "Messages", "Mensajes", "Mensagens", "Wiadomości", "Сообщения", "Mesajlar", "メッセージ", "消息", "메시지")
row("World", "Monde", "Mundo", "Mundo", "Świat", "Мир", "Dünya", "ワールド", "世界", "월드")
row("Appearance & HUD", "Apparence et interface", "Aspecto e interfaz", "Aparência e HUD", "Wygląd i interfejs", "Внешность и интерфейс", "Görünüm ve arayüz", "外見とHUD", "外观和界面", "외형 및 HUD")
row("Help & Recovery", "Aide et dépannage", "Ayuda y recuperación", "Ajuda e recuperação", "Pomoc i odzyskiwanie", "Помощь и восстановление", "Yardım ve kurtarma", "ヘルプと復旧", "帮助和恢复", "도움말 및 복구")
row("Open Control Help", "Ouvrir l’aide aux commandes", "Abrir la ayuda de controles", "Abrir a ajuda dos controles", "Otwórz pomoc sterowania", "Открыть помощь с управлением", "Kontrol yardımını aç", "操作ヘルプを開く", "打开操作帮助", "조작 도움말 열기")
row("No other players are connected.", "Aucun autre joueur n’est connecté.", "No hay otros jugadores conectados.", "Nenhum outro jogador está conectado.", "Żaden inny gracz nie jest połączony.", "Других игроков в игре нет.", "Bağlı başka oyuncu yok.", "ほかのプレイヤーは接続していません。", "没有其他玩家连接。", "연결된 다른 플레이어가 없습니다.")
row("Quick messages",
    "Messages rapides", "Mensajes rápidos", "Mensagens rápidas", "Szybkie wiadomości", "Быстрые сообщения", "Hızlı mesajlar", "クイックメッセージ", "快捷消息", "빠른 메시지")
row("Send", "Envoyer", "Enviar", "Enviar", "Wyślij", "Отправить", "Gönder", "送信", "发送", "보내기")
row("Connect another player to send messages.",
    "Un autre joueur doit rejoindre la partie pour envoyer des messages.", "Conecta a otro jugador para enviar mensajes.", "Conecte outro jogador para enviar mensagens.", "Połącz się z innym graczem, aby wysyłać wiadomości.", "Для отправки сообщений нужен ещё один игрок.", "Mesaj göndermek için başka bir oyuncu bağlanmalı.", "メッセージを送るには、他のプレイヤーの参加が必要です。", "需要有其他玩家加入才能发送消息。", "메시지를 보내려면 다른 플레이어가 참가해야 합니다.")
row("Come here!", "Viens ici !", "¡Ven aquí!", "Vem aqui!", "Chodź tutaj!", "Иди сюда!", "Buraya gel!", "こっちに来て！", "过来！", "이리 와!")
row("Look at this!", "Regarde ça !", "¡Mira esto!", "Olha isso!", "Spójrz na to!", "Посмотри!", "Şuna bak!", "これを見て！", "看这个！", "이것 좀 봐!")
row("Wait for me!", "Attends-moi !", "¡Espérame!", "Me espera!", "Zaczekaj na mnie!", "Подожди меня!", "Beni bekle!", "待って！", "等等我！", "기다려 줘!")
row("Thanks!", "Merci !", "¡Gracias!", "Obrigado!", "Dzięki!", "Спасибо!", "Teşekkürler!", "ありがとう！", "谢谢！", "고마워!")
row("Yes.", "Oui.", "Sí.", "Sim.", "Tak.", "Да.", "Evet.", "はい。", "好的。", "응.")
row("No.", "Non.", "No.", "Não.", "Nie.", "Нет.", "Hayır.", "いいえ。", "不。", "아니.")
row("I'm going to sleep.", "Je vais dormir.", "Me voy a dormir.", "Vou dormir.", "Idę spać.", "Я иду спать.", "Uyumaya gidiyorum.", "寝るね。", "我去睡觉了。", "자러 갈게.")
row("Invite friends",
    "Inviter des amis", "Invitar amigos", "Convidar amigos", "Zaproś znajomych", "Пригласить друзей", "Arkadaş davet et", "フレンドを招待", "邀请好友", "친구 초대")
row("Change your look",
    "Changer d'apparence", "Cambiar tu aspecto", "Mudar sua aparência", "Zmień wygląd", "Изменить внешность", "Görünümünü değiştir", "見た目を変える", "更改外观", "외형 변경")
row("Show name tags",
    "Afficher les noms", "Mostrar nombres", "Mostrar nomes", "Pokaż imiona", "Показать имена", "İsimleri göster", "名前を表示", "显示名字", "이름표 표시")
row("Hide name tags",
    "Masquer les noms", "Ocultar nombres", "Ocultar nomes", "Ukryj imiona", "Скрыть имена", "İsimleri gizle", "名前を隠す", "隐藏名字", "이름표 숨기기")
row("Show the status",
    "Afficher le statut", "Mostrar el estado", "Mostrar o status", "Pokaż stan", "Показать статус", "Durumu göster", "ステータスを表示", "显示状态", "상태 표시")
row("Hide the status",
    "Masquer le statut", "Ocultar el estado", "Ocultar o status", "Ukryj stan", "Скрыть статус", "Durumu gizle", "ステータスを隠す", "隐藏状态", "상태 숨기기")
row("Type",
    "Saisie", "Escribir", "Digitar", "Wpisz", "Ввод", "Yaz", "入力", "输入", "입력")
row("Space",
    "Espace", "Espacio", "Espaço", "Spacja", "Пробел", "Boşluk", "スペース", "空格", "띄어쓰기")
row("{0} is fighting.",
    "{0} est en plein combat.", "{0} está luchando.", "{0} está lutando.", "{0} walczy.",
    "{0} сражается.", "{0} savaşıyor.", "{0}が戦闘中です。", "{0}正在战斗。", "{0} 님이 전투 중입니다.")
row("{0} won the fight.",
    "{0} a gagné le combat.", "{0} ganó el combate.", "{0} venceu a luta.", "{0} wygrywa walkę.",
    "{0} победил в бою.", "{0} savaşı kazandı.", "{0}が戦闘に勝利しました。", "{0}赢得了战斗。", "{0} 님이 전투에서 이겼습니다.")
row("{0} lost the fight.",
    "{0} a perdu le combat.", "{0} perdió el combate.", "{0} perdeu a luta.", "{0} przegrywa walkę.",
    "{0} проиграл бой.", "{0} savaşı kaybetti.", "{0}が戦闘に敗れました。", "{0}输掉了战斗。", "{0} 님이 전투에서 졌습니다.")
row("{0}'s fight is over.",
    "Le combat de {0} est terminé.", "El combate de {0} ha terminado.", "A luta de {0} acabou.", "Walka gracza {0} dobiegła końca.",
    "Бой игрока {0} окончен.", "{0} adlı oyuncunun savaşı bitti.", "{0}の戦闘が終わりました。", "{0}的战斗结束了。", "{0} 님의 전투가 끝났습니다.")
row("Delete",
    "Effacer", "Borrar", "Apagar", "Usuń", "Стереть", "Sil", "削除", "删除", "지우기")
row("Recent",
    "Récents", "Recientes", "Recentes", "Ostatnie", "Недавние", "Son kullanılanlar", "最近", "最近", "최근")
row("Select",
    "Choisir", "Elegir", "Selecionar", "Wybierz", "Выбрать", "Seç", "選択", "选择", "선택")
row("Back",
    "Retour", "Atrás", "Voltar", "Wstecz", "Назад", "Geri", "戻る", "返回", "뒤로")
row("Close",
    "Fermer", "Cerrar", "Fechar", "Zamknij", "Закрыть", "Kapat", "閉じる", "关闭", "닫기")

# ---------------------------------------------------------------- joining: copying the host's world
row("Copying the host's world…",
    "Copie du monde de l'hôte…", "Copiando el mundo del anfitrión…", "Copiando o mundo do anfitrião…", "Kopiowanie świata gospodarza…",
    "Копирование мира хоста…", "Kurucunun dünyası kopyalanıyor…", "ホストの世界をコピー中…", "正在复制房主的世界…", "호스트의 세계를 복사하는 중…")
row("Could not copy the host's world.",
    "Impossible de copier le monde de l'hôte.", "No se pudo copiar el mundo del anfitrión.", "Não foi possível copiar o mundo do anfitrião.",
    "Nie udało się skopiować świata gospodarza.", "Не удалось скопировать мир хоста.", "Kurucunun dünyası kopyalanamadı.",
    "ホストの世界をコピーできませんでした。", "无法复制房主的世界。", "호스트의 세계를 복사하지 못했습니다.")
row("Connecting to {0}…",
    "Connexion à {0}…", "Conectando con {0}…", "Conectando a {0}…", "Łączenie z {0}…", "Подключение к {0}…", "{0} adresine bağlanılıyor…",
    "{0}に接続中…", "正在连接 {0}…", "{0}에 연결하는 중…")
row("Copying the host's world ({0}%)…",
    "Copie du monde de l'hôte ({0} %)…", "Copiando el mundo del anfitrión ({0} %)…", "Copiando o mundo do anfitrião ({0}%)…",
    "Kopiowanie świata gospodarza ({0}%)…", "Копирование мира хоста ({0}%)…", "Kurucunun dünyası kopyalanıyor (%{0})…",
    "ホストの世界をコピー中（{0}%）…", "正在复制房主的世界（{0}%）…", "호스트의 세계를 복사하는 중 ({0}%)…")
row("World copied. Loading it…",
    "Monde copié. Chargement…", "Mundo copiado. Cargando…", "Mundo copiado. Carregando…", "Świat skopiowany. Wczytywanie…",
    "Мир скопирован. Загрузка…", "Dünya kopyalandı. Yükleniyor…", "コピー完了。ロード中…", "世界已复制，正在载入…", "복사 완료. 불러오는 중…")
row("Could not start a connection to {0}.",
    "Impossible de lancer la connexion à {0}.", "No se pudo iniciar la conexión con {0}.", "Não foi possível iniciar a conexão com {0}.",
    "Nie udało się rozpocząć połączenia z {0}.", "Не удалось начать подключение к {0}.", "{0} bağlantısı başlatılamadı.",
    "{0}への接続を開始できませんでした。", "无法开始连接 {0}。", "{0}에 연결을 시작하지 못했습니다.")
row("Could not reach the host at {0}. Make sure they are hosting and already in their world. Over the internet, their router has to forward port {1}.",
    "Impossible de joindre l'hôte à {0}. Vérifie qu'il héberge et qu'il est déjà dans son monde. Par Internet, sa box doit rediriger le port {1}.",
    "No se pudo contactar con el anfitrión en {0}. Asegúrate de que tenga la partida creada y ya esté en su mundo. Por internet, su router debe redirigir el puerto {1}.",
    "Não foi possível alcançar o anfitrião em {0}. Confira se ele está hospedando e já está no mundo dele. Pela internet, o roteador dele precisa redirecionar a porta {1}.",
    "Nie można połączyć się z gospodarzem pod {0}. Upewnij się, że założył grę i jest już w swoim świecie. Przez internet jego router musi przekierować port {1}.",
    "Не удалось связаться с хостом по адресу {0}. Убедись, что он создал игру и уже находится в своём мире. Через интернет его роутер должен перенаправлять порт {1}.",
    "{0} adresindeki kurucuya ulaşılamadı. Oyunu kurduğundan ve dünyasında olduğundan emin ol. İnternet üzerinden modeminin {1} portunu yönlendirmesi gerekir.",
    "{0}のホストに接続できませんでした。ホストしていて、すでに自分の世界にいるか確認してください。インターネット経由の場合は、ホストのルーターでポート{1}を転送する必要があります。",
    "无法连接到 {0} 的房主。请确认对方已创建游戏并已进入自己的世界。通过互联网连接时，对方的路由器需要转发端口 {1}。",
    "{0}의 호스트에 연결할 수 없습니다. 호스트하고 있고 이미 자기 세계에 들어가 있는지 확인하세요. 인터넷으로는 호스트의 공유기가 포트 {1}을(를) 포워딩해야 합니다.")
row("The host stopped sending the world. Check the connection and try again.",
    "L'hôte a cessé d'envoyer le monde. Vérifie la connexion et réessaie.",
    "El anfitrión dejó de enviar el mundo. Revisa la conexión e inténtalo de nuevo.",
    "O anfitrião parou de enviar o mundo. Verifique a conexão e tente de novo.",
    "Gospodarz przestał wysyłać świat. Sprawdź połączenie i spróbuj ponownie.",
    "Хост перестал отправлять мир. Проверь подключение и попробуй снова.",
    "Kurucu dünyayı göndermeyi bıraktı. Bağlantını kontrol edip tekrar dene.",
    "ホストからの世界の送信が止まりました。接続を確認してもう一度試してください。",
    "房主停止了发送世界。请检查连接后重试。",
    "호스트가 세계 전송을 멈췄습니다. 연결을 확인하고 다시 시도하세요.")
row("Could not read the host's world: {0}",
    "Impossible de lire le monde de l'hôte : {0}", "No se pudo leer el mundo del anfitrión: {0}", "Não foi possível ler o mundo do anfitrião: {0}",
    "Nie udało się odczytać świata gospodarza: {0}", "Не удалось прочитать мир хоста: {0}", "Kurucunun dünyası okunamadı: {0}",
    "ホストの世界を読み込めませんでした：{0}", "无法读取房主的世界：{0}", "호스트의 세계를 읽지 못했습니다: {0}")
row("Could not import the host's world: {0}",
    "Impossible d'importer le monde de l'hôte : {0}", "No se pudo importar el mundo del anfitrión: {0}", "Não foi possível importar o mundo do anfitrião: {0}",
    "Nie udało się zaimportować świata gospodarza: {0}", "Не удалось импортировать мир хоста: {0}", "Kurucunun dünyası içe aktarılamadı: {0}",
    "ホストの世界を取り込めませんでした：{0}", "无法导入房主的世界：{0}", "호스트의 세계를 가져오지 못했습니다: {0}")
row("Could not load the host's world: {0}",
    "Impossible de charger le monde de l'hôte : {0}", "No se pudo cargar el mundo del anfitrión: {0}", "Não foi possível carregar o mundo do anfitrião: {0}",
    "Nie udało się wczytać świata gospodarza: {0}", "Не удалось загрузить мир хоста: {0}", "Kurucunun dünyası yüklenemedi: {0}",
    "ホストの世界をロードできませんでした：{0}", "无法载入房主的世界：{0}", "호스트의 세계를 불러오지 못했습니다: {0}")

# ---------------------------------------------------------------- session status
row("Connecting…",
    "Connexion…", "Conectando…", "Conectando…", "Łączenie…", "Подключение…", "Bağlanılıyor…", "接続中…", "正在连接…", "연결하는 중…")
row("Connection refused",
    "Connexion refusée", "Conexión rechazada", "Conexão recusada", "Połączenie odrzucone", "Подключение отклонено", "Bağlantı reddedildi",
    "接続を拒否されました", "连接被拒绝", "연결이 거부되었습니다")
row("Hosting",
    "Tu héberges", "Partida creada", "Hospedando", "Twoja gra", "Ты хост", "Oyunu kurdun", "ホスト中", "你是房主", "호스트 중")
row("Waiting for players…",
    "En attente de joueurs…", "Esperando jugadores…", "Aguardando jogadores…", "Czekanie na graczy…", "Ожидание игроков…", "Oyuncular bekleniyor…",
    "プレイヤーを待っています…", "等待玩家加入…", "플레이어를 기다리는 중…")
row("With {0}",
    "Avec {0}", "Con {0}", "Com {0}", "Gracze: {0}", "Игроки: {0}", "Oyuncular: {0}", "参加者：{0}", "玩家：{0}", "참가자: {0}")
row("In {0}'s world",
    "Dans le monde de {0}", "En el mundo de {0}", "No mundo de {0}", "W świecie gracza {0}", "В мире игрока {0}", "{0} adlı oyuncunun dünyasında",
    "{0}の世界", "在 {0} 的世界", "{0}의 세계")

# ---------------------------------------------------------------- announcements
row("{0} joined.",
    "{0} a rejoint la partie.", "{0} se ha unido.", "{0} entrou.", "{0} dołączył(a).", "{0} присоединяется.", "{0} katıldı.",
    "{0}が参加しました。", "{0} 加入了游戏。", "{0} 님이 참가했습니다.")
row("{0} left.",
    "{0} a quitté la partie.", "{0} se ha ido.", "{0} saiu.", "{0} opuścił(a) grę.", "{0} выходит из игры.", "{0} ayrıldı.",
    "{0}が退出しました。", "{0} 离开了游戏。", "{0} 님이 나갔습니다.")
row("{0} could not join: they have co-op mod {1}, you have {2}. You both need the same version.",
    "{0} n'a pas pu rejoindre : il a le mod coop {1}, tu as {2}. Il vous faut la même version.",
    "{0} no pudo unirse: tiene el mod cooperativo {1} y tú el {2}. Necesitáis la misma versión.",
    "{0} não conseguiu entrar: tem o mod co-op {1} e você tem {2}. Vocês precisam da mesma versão.",
    "{0} nie może dołączyć: ma mod co-op {1}, a ty {2}. Potrzebujecie tej samej wersji.",
    "{0} не может присоединиться: у него мод кооператива {1}, у тебя {2}. Нужна одна и та же версия.",
    "{0} katılamadı: onda ortak oyun modu {1}, sende {2} var. İkinizde de aynı sürüm olmalı.",
    "{0}は参加できませんでした。相手の協力プレイMODは{1}、あなたは{2}です。同じバージョンが必要です。",
    "{0} 无法加入：对方的联机模组是 {1}，你的是 {2}。你们需要相同的版本。",
    "{0} 님은 참가할 수 없습니다. 상대의 협동 모드는 {1}, 내 모드는 {2}입니다. 같은 버전이 필요합니다.")
row("You joined {0}'s game.",
    "Tu as rejoint la partie de {0}.", "Te has unido a la partida de {0}.", "Você entrou na partida de {0}.", "Dołączono do gry gracza {0}.",
    "Подключено к игре {0}.", "{0} adlı oyuncunun oyununa katıldın.", "{0}のゲームに参加しました。", "你加入了 {0} 的游戏。", "{0}의 게임에 참가했습니다.")
row("The host turned you away. {0}",
    "L'hôte a refusé ta connexion. {0}", "El anfitrión rechazó tu conexión. {0}", "O anfitrião recusou sua conexão. {0}",
    "Gospodarz odrzucił połączenie. {0}", "Хост отклонил подключение. {0}", "Kurucu bağlantını reddetti. {0}",
    "ホストに接続を断られました。{0}", "房主拒绝了你的连接。{0}", "호스트가 연결을 거부했습니다. {0}")
row("The host has a different version of the co-op mod. You both need the same version.",
    "L'hôte a une autre version du mod coop. Il vous faut la même version.",
    "El anfitrión tiene otra versión del mod cooperativo. Necesitáis la misma versión.",
    "O anfitrião tem outra versão do mod co-op. Vocês precisam da mesma versão.",
    "Gospodarz ma inną wersję moda co-op. Potrzebujecie tej samej wersji.",
    "У хоста другая версия мода кооператива. Нужна одна и та же версия.",
    "Kurucuda ortak oyun modunun farklı bir sürümü var. İkinizde de aynı sürüm olmalı.",
    "ホストの協力プレイMODのバージョンが違います。同じバージョンが必要です。",
    "房主的联机模组版本不同。你们需要相同的版本。",
    "호스트의 협동 모드 버전이 다릅니다. 같은 버전이 필요합니다.")
row("Could not join. {0}",
    "Impossible de rejoindre. {0}", "No se pudo unir. {0}", "Não foi possível entrar. {0}", "Nie udało się dołączyć. {0}",
    "Не удалось присоединиться. {0}", "Katılınamadı. {0}", "参加できませんでした。{0}", "无法加入。{0}", "참가하지 못했습니다. {0}")
row("Could not reach {0}:{1}. Make sure the host is hosting. Over the internet, port {1} has to be forwarded to their PC.",
    "Impossible de joindre {0}:{1}. Vérifie que l'hôte héberge. Par Internet, le port {1} doit être redirigé vers son PC.",
    "No se pudo contactar con {0}:{1}. Asegúrate de que el anfitrión tenga la partida creada. Por internet, el puerto {1} debe redirigirse a su PC.",
    "Não foi possível alcançar {0}:{1}. Confira se o anfitrião está hospedando. Pela internet, a porta {1} precisa ser redirecionada para o PC dele.",
    "Nie można połączyć się z {0}:{1}. Upewnij się, że gospodarz założył grę. Przez internet port {1} musi być przekierowany na jego komputer.",
    "Не удалось связаться с {0}:{1}. Убедись, что хост создал игру. Через интернет порт {1} должен быть перенаправлен на его ПК.",
    "{0}:{1} adresine ulaşılamadı. Kurucunun oyunu kurduğundan emin ol. İnternet üzerinden {1} portu onun bilgisayarına yönlendirilmelidir.",
    "{0}:{1}に接続できませんでした。ホストしているか確認してください。インターネット経由の場合は、ポート{1}をホストのPCへ転送する必要があります。",
    "无法连接到 {0}:{1}。请确认房主已创建游戏。通过互联网连接时，端口 {1} 需要转发到对方的电脑。",
    "{0}:{1}에 연결할 수 없습니다. 호스트하고 있는지 확인하세요. 인터넷으로는 포트 {1}을(를) 호스트의 PC로 포워딩해야 합니다.")
row("No reply from the host. Trying again ({0} of {1})…",
    "Pas de réponse de l'hôte. Nouvel essai ({0} sur {1})…", "El anfitrión no responde. Reintentando ({0} de {1})…",
    "Sem resposta do anfitrião. Tentando de novo ({0} de {1})…", "Brak odpowiedzi od gospodarza. Kolejna próba ({0} z {1})…",
    "Хост не отвечает. Повторная попытка ({0} из {1})…", "Kurucudan yanıt yok. Yeniden deneniyor ({0}/{1})…",
    "ホストから応答がありません。再試行中（{0}/{1}）…", "房主没有回应。正在重试（{0}/{1}）…", "호스트의 응답이 없습니다. 다시 시도하는 중 ({0}/{1})…")
row("Welcome back. Your inventory and progress are restored.",
    "Bon retour. Ton inventaire et ta progression sont restaurés.", "Bienvenido de nuevo. Tu inventario y tu progreso se han restaurado.",
    "Bem-vindo de volta. Seu inventário e seu progresso foram restaurados.", "Witaj z powrotem. Ekwipunek i postępy zostały przywrócone.",
    "С возвращением. Инвентарь и прогресс восстановлены.", "Tekrar hoş geldin. Envanterin ve ilerlemen geri yüklendi.",
    "おかえりなさい。インベントリと進行状況を復元しました。", "欢迎回来。你的物品栏和进度已恢复。", "다시 오신 것을 환영합니다. 인벤토리와 진행 상황을 복원했습니다.")
row("You start with a fresh inventory.",
    "Tu commences avec un inventaire vide.", "Empiezas con un inventario nuevo.", "Você começa com um inventário novo.", "Zaczynasz z nowym ekwipunkiem.",
    "Ты начинаешь с новым инвентарём.", "Yeni bir envanterle başlıyorsun.", "新しいインベントリで始めます。", "你将使用全新的物品栏开始。", "새 인벤토리로 시작합니다.")
row("Your inventory could not be restored. You have the host's copy for now.",
    "Ton inventaire n'a pas pu être restauré. Tu as la copie de l'hôte pour l'instant.",
    "No se pudo restaurar tu inventario. Por ahora tienes la copia del anfitrión.",
    "Não foi possível restaurar seu inventário. Por enquanto você está com a cópia do anfitrião.",
    "Nie udało się przywrócić ekwipunku. Na razie masz kopię gospodarza.",
    "Не удалось восстановить инвентарь. Пока у тебя копия хоста.",
    "Envanterin geri yüklenemedi. Şimdilik kurucunun kopyası sende.",
    "インベントリを復元できませんでした。今はホストのコピーを使っています。",
    "无法恢复你的物品栏。暂时使用房主的副本。",
    "인벤토리를 복원하지 못했습니다. 지금은 호스트의 사본을 사용합니다.")
row("Everyone is asleep. The night passes.",
    "Tout le monde dort. La nuit passe.", "Todos duermen. La noche pasa.", "Todos estão dormindo. A noite passa.", "Wszyscy śpią. Noc mija.",
    "Все спят. Ночь проходит.", "Herkes uyuyor. Gece geçiyor.", "全員が眠りました。夜が明けます。", "所有人都睡着了，夜晚过去了。", "모두 잠들었습니다. 밤이 지나갑니다.")
row("Waiting for everyone to sleep.",
    "En attente que tout le monde dorme.", "Esperando a que todos duerman.", "Aguardando todos dormirem.", "Czekanie, aż wszyscy zasną.",
    "Ждём, пока все уснут.", "Herkesin uyuması bekleniyor.", "全員が眠るのを待っています。", "等待所有人入睡。", "모두 잠들기를 기다리는 중입니다.")
row("You sleep and recover. The night only passes when everyone sleeps.",
    "Tu dors et récupères. La nuit ne passe que quand tout le monde dort.",
    "Duermes y te recuperas. La noche solo pasa cuando todos duermen.",
    "Você dorme e se recupera. A noite só passa quando todos dormem.",
    "Śpisz i odpoczywasz. Noc mija dopiero, gdy wszyscy śpią.",
    "Ты спишь и восстанавливаешься. Ночь пройдёт, только когда уснут все.",
    "Uyuyor ve dinleniyorsun. Gece ancak herkes uyuyunca geçer.",
    "眠って回復します。夜は全員が眠ったときだけ明けます。",
    "你在睡觉恢复体力。只有所有人都睡着，夜晚才会过去。",
    "잠을 자며 회복합니다. 밤은 모두가 잠들어야 지나갑니다.")
row("A friend invited you. Go back to the main menu to join.",
    "Un ami t'a invité. Retourne au menu principal pour le rejoindre.", "Un amigo te ha invitado. Vuelve al menú principal para unirte.",
    "Um amigo convidou você. Volte ao menu principal para entrar.", "Znajomy cię zaprosił. Wróć do menu głównego, aby dołączyć.",
    "Друг пригласил тебя. Вернись в главное меню, чтобы присоединиться.", "Bir arkadaşın seni davet etti. Katılmak için ana menüye dön.",
    "フレンドから招待されました。参加するにはメインメニューに戻ってください。", "好友邀请了你。返回主菜单即可加入。", "친구가 초대했습니다. 참가하려면 메인 메뉴로 돌아가세요.")
row("Joining {0}…",
    "Connexion à la partie de {0}…", "Uniéndose a {0}…", "Entrando na partida de {0}…", "Dołączanie do {0}…", "Присоединение к {0}…",
    "{0} adlı oyuncuya katılınıyor…", "{0}に参加中…", "正在加入 {0}…", "{0}에 참가하는 중…")
row("Joining your friend…",
    "Connexion à la partie de ton ami…", "Uniéndose a tu amigo…", "Entrando na partida do seu amigo…", "Dołączanie do znajomego…",
    "Присоединение к другу…", "Arkadaşına katılınıyor…", "フレンドに参加中…", "正在加入好友…", "친구에게 참가하는 중…")
row("Could not enter your friend's game ({0}).",
    "Impossible d'entrer dans la partie de ton ami ({0}).", "No se pudo entrar en la partida de tu amigo ({0}).",
    "Não foi possível entrar na partida do seu amigo ({0}).", "Nie udało się wejść do gry znajomego ({0}).",
    "Не удалось войти в игру друга ({0}).", "Arkadaşının oyununa girilemedi ({0}).",
    "フレンドのゲームに入れませんでした（{0}）。", "无法进入好友的游戏（{0}）。", "친구의 게임에 들어가지 못했습니다 ({0}).")
row("That Steam game is not a co-op session.",
    "Cette partie Steam n'est pas une session coop.", "Esa partida de Steam no es una sesión cooperativa.",
    "Essa partida da Steam não é uma sessão co-op.", "Ta gra na Steamie nie jest sesją co-op.",
    "Эта игра в Steam не является сессией кооператива.", "O Steam oyunu bir ortak oyun oturumu değil.",
    "そのSteamのゲームは協力プレイのセッションではありません。", "这个 Steam 游戏不是联机合作会话。", "그 Steam 게임은 협동 세션이 아닙니다.")
row("Your friend's co-op mod does not match yours. You both need the same release.",
    "Le mod coop de ton ami ne correspond pas au tien. Il vous faut la même version.",
    "El mod cooperativo de tu amigo no coincide con el tuyo. Necesitáis la misma versión.",
    "O mod co-op do seu amigo não é igual ao seu. Vocês precisam da mesma versão.",
    "Mod co-op znajomego nie pasuje do twojego. Potrzebujecie tej samej wersji.",
    "Мод кооператива у друга не совпадает с твоим. Нужна одна и та же версия.",
    "Arkadaşının ortak oyun modu seninkiyle uyuşmuyor. İkinizde de aynı sürüm olmalı.",
    "フレンドの協力プレイMODがあなたのものと合いません。同じバージョンが必要です。",
    "好友的联机模组与你的不匹配。你们需要相同的版本。",
    "친구의 협동 모드가 내 것과 맞지 않습니다. 같은 버전이 필요합니다.")
row("Your friend has co-op mod {0}, you have {1}. You both need the same version.",
    "Ton ami a le mod coop {0}, tu as {1}. Il vous faut la même version.",
    "Tu amigo tiene el mod cooperativo {0} y tú el {1}. Necesitáis la misma versión.",
    "Seu amigo tem o mod co-op {0} e você tem {1}. Vocês precisam da mesma versão.",
    "Znajomy ma mod co-op {0}, a ty {1}. Potrzebujecie tej samej wersji.",
    "У друга мод кооператива {0}, у тебя {1}. Нужна одна и та же версия.",
    "Arkadaşında ortak oyun modu {0}, sende {1} var. İkinizde de aynı sürüm olmalı.",
    "フレンドの協力プレイMODは{0}、あなたは{1}です。同じバージョンが必要です。",
    "好友的联机模组是 {0}，你的是 {1}。你们需要相同的版本。",
    "친구의 협동 모드는 {0}, 내 모드는 {1}입니다. 같은 버전이 필요합니다.")
row("Inviting works while you host on Steam.",
    "L'invitation fonctionne quand tu héberges sur Steam.", "Solo puedes invitar mientras tienes una partida creada en Steam.",
    "Convidar funciona enquanto você hospeda na Steam.", "Zapraszać można, gdy grę założono przez Steam.",
    "Приглашать можно, когда игра создана через Steam.", "Davet etmek, Steam'de oyun kurduğunda çalışır.",
    "招待はSteamでホストしているときに使えます。", "只有通过 Steam 创建游戏时才能邀请。", "초대는 Steam으로 호스트할 때 사용할 수 있습니다.")
row("Co-op mod {0} was installed from the Workshop. Restart the game to use it.",
    "Le mod coop {0} a été installé depuis le Workshop. Relance le jeu pour l'utiliser.",
    "El mod cooperativo {0} se instaló desde el Workshop. Reinicia el juego para usarlo.",
    "O mod co-op {0} foi instalado pelo Workshop. Reinicie o jogo para usá-lo.",
    "Mod co-op {0} został zainstalowany z Warsztatu. Uruchom grę ponownie, aby go użyć.",
    "Мод кооператива {0} установлен из Мастерской. Перезапусти игру, чтобы им воспользоваться.",
    "Ortak oyun modu {0} Atölye'den kuruldu. Kullanmak için oyunu yeniden başlat.",
    "協力プレイMOD {0}をワークショップからインストールしました。使うにはゲームを再起動してください。",
    "已从创意工坊安装联机模组 {0}。请重启游戏以使用。",
    "창작마당에서 협동 모드 {0}을(를) 설치했습니다. 사용하려면 게임을 다시 시작하세요.")
row("Could not install the co-op mod update from the Workshop: {0}",
    "Impossible d'installer la mise à jour du mod coop depuis le Workshop : {0}",
    "No se pudo instalar la actualización del mod cooperativo desde el Workshop: {0}",
    "Não foi possível instalar a atualização do mod co-op pelo Workshop: {0}",
    "Nie udało się zainstalować aktualizacji moda co-op z Warsztatu: {0}",
    "Не удалось установить обновление мода кооператива из Мастерской: {0}",
    "Ortak oyun modu güncellemesi Atölye'den kurulamadı: {0}",
    "ワークショップから協力プレイMODの更新をインストールできませんでした：{0}",
    "无法从创意工坊安装联机模组更新：{0}",
    "창작마당에서 협동 모드 업데이트를 설치하지 못했습니다: {0}")

row("Hosting co-op in Graveyard Keeper 2",
    "Héberge une partie coop de Graveyard Keeper 2", "Organiza una partida cooperativa de Graveyard Keeper 2",
    "Hospedando co-op em Graveyard Keeper 2", "Prowadzi grę co-op w Graveyard Keeper 2", "Создал кооператив в Graveyard Keeper 2",
    "Graveyard Keeper 2'de ortak oyun kurdu", "Graveyard Keeper 2で協力プレイをホスト中", "正在 Graveyard Keeper 2 中开联机合作",
    "Graveyard Keeper 2 협동 호스트 중")
row("Connected to {0}.",
    "Connecté à {0}.", "Conectado a {0}.", "Conectado a {0}.", "Połączono z {0}.", "Подключено к {0}.", "{0} adresine bağlanıldı.",
    "{0}に接続しました。", "已连接到 {0}。", "{0}에 연결되었습니다.")

# ---------------------------------------------------------------- watching a scene together
row("A scene is starting",
    "Une scène commence", "Empieza una escena", "Uma cena está começando", "Zaczyna się scena", "Начинается сцена", "Bir sahne başlıyor",
    "シーンが始まります", "剧情即将开始", "장면이 시작됩니다")
row("{0} started a scene.",
    "{0} a lancé une scène.", "{0} ha iniciado una escena.", "{0} iniciou uma cena.",
    "{0} rozpoczyna scenę.", "{0} запускает сцену.", "{0} bir sahne başlattı.",
    "{0}がシーンを開始しました。", "{0} 触发了剧情。", "{0} 님이 장면을 시작했습니다.")
row("Watching together.",
    "Vous regardez ensemble.", "Lo veis juntos.", "Vocês assistem juntos.", "Oglądacie razem.", "Вы смотрите вместе.", "Birlikte izliyorsunuz.",
    "一緒に見ています。", "一起观看中。", "함께 보는 중입니다.")
row("You keep playing.",
    "Vous continuez à jouer.", "Sigues jugando.", "Você continua jogando.", "Grasz dalej.", "Вы продолжаете играть.", "Oynamaya devam ediyorsun.",
    "プレイを続けます。", "你继续游戏。", "계속 플레이합니다.")
row("Teleporting in {0} s.",
    "Téléportation dans {0} s.", "Teletransporte en {0} s.", "Teleporte em {0} s.", "Teleportacja za {0} s.", "Телепортация через {0} с.", "{0} sn sonra ışınlanılıyor.",
    "あと{0}秒で移動します。", "{0} 秒后传送。", "{0}초 후 순간이동합니다.")
row("Teleport",
    "Se téléporter", "Teletransportarse", "Teleportar", "Teleportuj się", "Телепортироваться", "Işınlan", "移動する", "传送", "순간이동")
row("Do not teleport",
    "Rester ici", "Quedarse aquí", "Ficar aqui", "Zostań tutaj", "Остаться здесь", "Burada kal", "ここに残る", "留在原地", "여기 남기")
row("Watching a scene",
    "Vous regardez une scène", "Viendo una escena", "Assistindo a uma cena", "Oglądasz scenę", "Вы смотрите сцену", "Sahne izliyorsun",
    "シーンを観覧中", "正在观看剧情", "장면 관람 중")
row("Stop watching",
    "Arrêter de regarder", "Dejar de ver", "Parar de assistir", "Przestań oglądać", "Перестать смотреть", "İzlemeyi bırak",
    "観覧をやめる", "停止观看", "그만 보기")

# ---------------------------------------------------------------- chat and the status window
row("Say:",
    "Dire :", "Decir:", "Dizer:", "Powiedz:", "Сказать:", "Söyle:", "発言：", "说：", "말하기:")
row("Connecting",
    "Connexion", "Conectando", "Conectando", "Łączenie", "Подключение", "Bağlanılıyor", "接続中", "正在连接", "연결 중")
row("Copying the world",
    "Copie du monde", "Copiando el mundo", "Copiando o mundo", "Kopiowanie świata", "Копирование мира", "Dünya kopyalanıyor",
    "世界をコピー中", "正在复制世界", "세계 복사 중")
row("Loading the world",
    "Chargement du monde", "Cargando el mundo", "Carregando o mundo", "Wczytywanie świata", "Загрузка мира", "Dünya yükleniyor",
    "世界をロード中", "正在载入世界", "세계 불러오는 중")
row("Together",
    "Ensemble", "Juntos", "Juntos", "Razem", "Вместе", "Birlikte", "いっしょに", "已会合", "함께")
row("Something went wrong",
    "Un problème est survenu", "Algo salió mal", "Algo deu errado", "Coś poszło nie tak", "Что-то пошло не так", "Bir şeyler ters gitti",
    "問題が発生しました", "出了点问题", "문제가 발생했습니다")
row("OK",
    "OK", "Aceptar", "OK", "OK", "ОК", "Tamam", "OK", "确定", "확인")


# ---------------------------------------------------------------- the host's night setting (0.65.0)
row("The night passes when",
    "La nuit passe quand", "La noche pasa cuando", "A noite passa quando", "Noc mija, gdy", "Ночь проходит, когда", "Gece şu durumda geçer:",
    "夜が明ける条件", "夜晚过去的条件", "밤이 지나가는 조건")
row("Everyone Sleeps",
    "Tout le monde dort", "Todos duermen", "Todos dormem", "Wszyscy śpią", "Спят все", "Herkes uyuyunca",
    "全員が眠る", "所有人都睡着", "모두 잠들 때")
row("Leader Sleeps", "Le chef dort", "El líder duerme", "O líder dorme", "Lider śpi", "Спит лидер", "Lider uyuyunca", "リーダーが眠る", "队长睡着", "리더가 잠들 때")
row("Your sleep passes the night for everyone. The others' clock jumps ahead with yours.",
    "Ton sommeil fait passer la nuit pour tous. L'horloge des autres avance avec la tienne.",
    "Tu sueño hace pasar la noche para todos. El reloj de los demás avanza con el tuyo.",
    "Seu sono faz a noite passar para todos. O relógio dos outros avança junto com o seu.",
    "Twój sen sprawia, że noc mija dla wszystkich. Zegar pozostałych przesuwa się razem z twoim.",
    "Твой сон проводит ночь для всех. Часы остальных переводятся вместе с твоими.",
    "Senin uykun geceyi herkes için geçirir. Diğerlerinin saati de seninkiyle ileri atlar.",
    "あなたが眠ると全員の夜が明けます。他のプレイヤーの時計もあなたに合わせて進みます。",
    "你睡觉时，所有人的夜晚都会过去。其他人的时钟会随你一起快进。",
    "당신이 자면 모두의 밤이 지나갑니다. 다른 사람들의 시계도 함께 앞당겨집니다.")
row("You sleep. The night passes for everyone.",
    "Tu dors. La nuit passe pour tout le monde.", "Duermes. La noche pasa para todos.", "Você dorme. A noite passa para todos.",
    "Śpisz. Noc mija dla wszystkich.", "Ты спишь. Ночь проходит для всех.", "Uyuyorsun. Gece herkes için geçiyor.",
    "あなたは眠りました。全員の夜が明けます。", "你睡着了。所有人的夜晚都过去了。", "잠이 들었습니다. 모두의 밤이 지나갑니다.")
row("{0} is asleep. The night passes.",
    "{0} dort. La nuit passe.", "{0} duerme. La noche pasa.", "{0} está dormindo. A noite passa.", "{0} śpi. Noc mija.",
    "{0} спит. Ночь проходит.", "{0} uyuyor. Gece geçiyor.", "{0}が眠りました。夜が明けます。", "{0}睡着了，夜晚过去了。", "{0} 님이 잠들었습니다. 밤이 지나갑니다.")

# ---------------------------------------------------------------- restored: added straight to the .cs files in 0.62-0.63.1
row('The session has ended', 'La session est terminée', 'La sesión ha terminado', 'A sessão terminou', 'Sesja się zakończyła', 'Сеанс завершён', 'Oturum sona erdi', 'セッションが終了しました', '联机已结束', '세션이 끝났습니다')
row("The connection to {0}'s game has ended. Nothing you do from here on is saved. OK takes you back to the main menu, where you can join again.", "La connexion à la partie de {0} est terminée. Rien de ce que tu fais à partir de maintenant n'est sauvegardé. OK te ramène au menu principal, où tu peux rejoindre à nouveau.", 'La conexión con la partida de {0} ha terminado. Nada de lo que hagas a partir de ahora se guarda. Aceptar te lleva al menú principal, donde puedes volver a unirte.', 'A conexão com o jogo de {0} terminou. Nada do que você fizer daqui em diante é salvo. OK leva você de volta ao menu principal, onde pode entrar de novo.', 'Połączenie z grą gracza {0} zostało zakończone. Nic, co zrobisz od teraz, nie zostanie zapisane. OK przeniesie cię do menu głównego, gdzie możesz dołączyć ponownie.', 'Соединение с игрой {0} прервано. Всё, что ты сделаешь дальше, не сохранится. ОК вернёт тебя в главное меню, где можно присоединиться снова.', '{0} adlı oyuncunun oyunuyla bağlantı sona erdi. Bundan sonra yaptıkların kaydedilmez. Tamam seni ana menüye götürür; oradan yeniden katılabilirsin.', '{0}のゲームとの接続が切れました。ここから先の行動は保存されません。OKでメインメニューに戻り、そこから再び参加できます。', '与{0}的游戏的连接已断开。之后的操作都不会被保存。按“确定”返回主菜单，可在那里重新加入。', '{0} 님의 게임과의 연결이 끊어졌습니다. 지금부터 하는 일은 저장되지 않습니다. 확인을 누르면 메인 메뉴로 돌아가며, 그곳에서 다시 참가할 수 있습니다.')
row('Could not reach {0} over Steam. Make sure they are hosting and already in their world, then try again.', "Impossible de joindre {0} via Steam. Vérifie qu'il héberge et qu'il est déjà dans son monde, puis réessaie.", 'No se pudo conectar con {0} por Steam. Comprueba que esté alojando y ya en su mundo, y vuelve a intentarlo.', 'Não foi possível alcançar {0} pela Steam. Veja se ele está hospedando e já no mundo dele, e tente de novo.', 'Nie udało się połączyć przez Steam z gospodarzem ({0}). Upewnij się, że hostuje i jest już w swoim świecie, i spróbuj ponownie.', 'Не удалось связаться через Steam с хостом ({0}). Убедись, что он хостит и уже в своём мире, и попробуй снова.', 'Steam üzerinden kurucuya ({0}) bağlanılamadı. Oyunu kurduğundan ve dünyasında olduğundan emin ol, sonra yeniden dene.', 'Steamで{0}に接続できませんでした。相手がホストしていて、すでに自分の世界にいることを確かめてから、もう一度試してください。', '无法通过 Steam 连接到{0}。请确认对方正在开房并且已经进入自己的世界，然后重试。', 'Steam으로 호스트({0})에게 연결하지 못했습니다. 상대가 호스트 중이고 이미 자기 세계에 있는지 확인한 뒤 다시 시도하세요.')
row('your friend', 'ton ami', 'tu amigo', 'seu amigo', 'twój znajomy', 'твой друг', 'arkadaşın', 'フレンド', '你的好友', '친구')
row('The host has co-op mod {0}, you have {1}. Both players need the same version.', "L'hôte a le mod coop {0}, tu as {1}. Les deux joueurs doivent avoir la même version.", 'El anfitrión tiene el mod cooperativo {0} y tú tienes {1}. Ambos jugadores necesitan la misma versión.', 'O anfitrião tem o mod co-op {0} e você tem {1}. Os dois jogadores precisam da mesma versão.', 'Gospodarz ma mod co-op {0}, a ty {1}. Obaj gracze potrzebują tej samej wersji.', 'У хоста кооп-мод {0}, у тебя {1}. Обоим игрокам нужна одна и та же версия.', 'Kurucuda co-op modu {0}, sende {1} var. İki oyuncunun da aynı sürüme ihtiyacı var.', 'ホストの協力プレイMODは{0}、あなたは{1}です。両方のプレイヤーが同じバージョンを使う必要があります。', '房主的联机模组是 {0}，你的是 {1}。双方需要使用相同的版本。', '호스트의 협동 모드는 {0}, 당신은 {1}입니다. 두 플레이어가 같은 버전을 사용해야 합니다.')
row('The host has a different co-op mod version; you have {0}. Both players need the same version.', "L'hôte a une autre version du mod coop ; tu as {0}. Les deux joueurs doivent avoir la même version.", 'El anfitrión tiene otra versión del mod cooperativo; tú tienes {0}. Ambos jugadores necesitan la misma versión.', 'O anfitrião tem outra versão do mod co-op; você tem {0}. Os dois jogadores precisam da mesma versão.', 'Gospodarz ma inną wersję moda co-op; ty masz {0}. Obaj gracze potrzebują tej samej wersji.', 'У хоста другая версия кооп-мода; у тебя {0}. Обоим игрокам нужна одна и та же версия.', 'Kurucuda co-op modunun farklı bir sürümü var; sende {0} var. İki oyuncunun da aynı sürüme ihtiyacı var.', 'ホストの協力プレイMODのバージョンが異なります（あなたは{0}）。両方のプレイヤーが同じバージョンを使う必要があります。', '房主的联机模组版本不同；你的是 {0}。双方需要使用相同的版本。', '호스트의 협동 모드 버전이 다릅니다(당신은 {0}). 두 플레이어가 같은 버전을 사용해야 합니다.')
row('The host has no loaded save slot. Save the game first, then retry.', "L'hôte n'a pas de sauvegarde chargée. Il doit d'abord sauvegarder, puis réessaie.", 'El anfitrión no tiene ninguna partida cargada. Que guarde primero y vuelve a intentarlo.', 'O anfitrião não tem um jogo salvo carregado. Ele precisa salvar primeiro; depois tente de novo.', 'Gospodarz nie ma wczytanego zapisu. Niech najpierw zapisze grę, potem spróbuj ponownie.', 'У хоста нет загруженного сохранения. Пусть сначала сохранится, потом попробуй снова.', 'Kurucunun yüklü bir kaydı yok. Önce kaydetsin, sonra tekrar dene.', 'ホストにロード済みのセーブデータがありません。先にセーブしてから、もう一度試してください。', '房主没有已加载的存档。请房主先存档，然后重试。', '호스트에 불러온 저장 데이터가 없습니다. 먼저 저장한 뒤 다시 시도하세요.')
row('The host is already sending a save to another player.', "L'hôte envoie déjà sa sauvegarde à un autre joueur.", 'El anfitrión ya está enviando su partida a otro jugador.', 'O anfitrião já está enviando o jogo salvo para outro jogador.', 'Gospodarz już wysyła swój zapis innemu graczowi.', 'Хост уже отправляет своё сохранение другому игроку.', 'Kurucu kaydını şu anda başka bir oyuncuya gönderiyor.', 'ホストは別のプレイヤーにセーブデータを送信中です。', '房主正在向另一位玩家发送存档。', '호스트가 이미 다른 플레이어에게 저장 데이터를 보내고 있습니다.')
row('You were brought back from the fight area.', 'Tu as été ramené hors de la zone de combat.', 'Te han sacado de la zona de combate.', 'Você foi trazido de volta da área de combate.', 'Zostałeś zabrany z obszaru walki.', 'Тебя вернули из зоны боя.', 'Savaş alanından geri getirildin.', '戦闘エリアから戻されました。', '你已被带离战斗区域。', '전투 지역에서 돌아왔습니다.')

row("Your friend's game is not open to join right now. If they are hosting, try again in a moment.",
    "La partie de ton ami n'est pas ouverte pour le moment. S'il héberge, réessaie dans un instant.",
    'La partida de tu amigo no está abierta ahora mismo. Si está alojando, vuelve a intentarlo en un momento.',
    'O jogo do seu amigo não está aberto para entrar agora. Se ele estiver hospedando, tente de novo em instantes.',
    'Gra twojego znajomego nie jest teraz otwarta. Jeśli hostuje, spróbuj ponownie za chwilę.',
    'Игра твоего друга сейчас закрыта для входа. Если он хостит, попробуй ещё раз чуть позже.',
    'Arkadaşının oyunu şu anda katılıma açık değil. Oyunu kuruyorsa birazdan yeniden dene.',
    'フレンドのゲームには今は参加できません。ホスト中なら、少し待ってからもう一度試してください。',
    '你好友的游戏目前无法加入。如果对方正在开房，请稍后再试。',
    '친구의 게임에 지금은 참가할 수 없습니다. 호스트 중이라면 잠시 후 다시 시도하세요.')

# Shared party rules.
T["Only the leader can advance the story."] = {
 'fr': "Seul le chef peut faire avancer l’histoire.", 'es': "Solo el líder puede avanzar la historia.",
 'pt-br': "Só o líder pode avançar a história.", 'pl': "Tylko lider może rozwijać fabułę.",
 'ru': "Только лидер может продвигать сюжет.", 'tr': "Hikâyeyi yalnızca lider ilerletebilir.",
 'ja': "リーダーだけがストーリーを進められます。", 'zh_cn': "只有队长可以推进剧情。", 'ko': "리더만 이야기를 진행할 수 있습니다."
}
T["{0} wants to sleep."] = {
 'fr': "{0} veut dormir.", 'es': "{0} quiere dormir.", 'pt-br': "{0} quer dormir.",
 'pl': "{0} chce iść spać.", 'ru': "{0} хочет спать.", 'tr': "{0} uyumak istiyor.",
 'ja': "{0}が眠りたがっています。", 'zh_cn': "{0}想要睡觉。", 'ko': "{0} 님이 잠을 자고 싶어 합니다."
}
for key in ["Waiting for everyone to sleep.", "You sleep. The night passes for everyone.", "{0} is asleep. The night passes.", "You sleep and recover. The night only passes when everyone sleeps."]:
 T.pop(key, None)

T.pop("Stop watching", None)

T["You are knocked out until the fight ends."] = {
 'fr': "Vous êtes hors combat jusqu’à la fin du combat.", 'es': "Estás fuera de combate hasta que termine la batalla.",
 'pt-br': "Você está fora de combate até a luta terminar.", 'pl': "Nie możesz walczyć do końca bitwy.",
 'ru': "Вы выведены из строя до конца боя.", 'tr': "Savaş bitene kadar dövüş dışısın.",
 'ja': "戦闘が終わるまで戦闘不能です。", 'zh_cn': "你已倒下，需等待战斗结束。", 'ko': "전투가 끝날 때까지 전투 불능입니다."
}

T.pop("Your sleep passes the night for everyone. The others' clock jumps ahead with yours.", None)
T["Skip opening tutorial for new games"] = {
 'fr': "Passer le tutoriel d’introduction dans les nouvelles parties", 'es': "Omitir el tutorial inicial en partidas nuevas",
 'pt-br': "Pular o tutorial inicial em novos jogos", 'pl': "Pomiń samouczek wprowadzający w nowych grach",
 'ru': "Пропускать вступительное обучение в новых играх", 'tr': "Yeni oyunlarda başlangıç öğreticisini atla",
 'ja': "新しいゲームで序盤のチュートリアルをスキップ", 'zh_cn': "新游戏跳过开场教程", 'ko': "새 게임에서 도입부 튜토리얼 건너뛰기"
}
T["Start at the crossroads with starter gear. Later tutorials still play."] = {
 'fr': "Commencez au carrefour avec l’équipement de départ. Les tutoriels suivants restent actifs.",
 'es': "Empieza en el cruce con el equipo inicial. Los tutoriales posteriores siguen activos.",
 'pt-br': "Comece no cruzamento com o equipamento inicial. Os tutoriais posteriores continuam ativos.",
 'pl': "Zacznij na rozdrożu z początkowym wyposażeniem. Późniejsze samouczki nadal się uruchamiają.",
 'ru': "Начните на перекрёстке с начальным снаряжением. Последующее обучение не пропускается.",
 'tr': "Başlangıç ekipmanıyla kavşakta başla. Sonraki öğreticiler devam eder.",
 'ja': "初期装備を持って分かれ道から開始します。以降のチュートリアルは通常どおりです。",
 'zh_cn': "携带初始装备从十字路口开始。后续教程仍会触发。",
 'ko': "시작 장비를 갖추고 갈림길에서 시작합니다. 이후 튜토리얼은 그대로 진행됩니다."
}
T["Your sleep puts everyone to bed and passes the night."] = {
 'fr': "Votre sommeil couche tout le monde et fait passer la nuit.", 'es': "Al dormir, todos se acuestan y pasa la noche.",
 'pt-br': "Quando você dorme, todos se deitam e a noite passa.", 'pl': "Twój sen kładzie wszystkich do łóżka i kończy noc.",
 'ru': "Когда вы ложитесь спать, все засыпают и наступает утро.", 'tr': "Uyuduğunda herkes yatar ve gece geçer.",
 'ja': "あなたが眠ると全員が就寝し、夜が明けます。", 'zh_cn': "你睡觉时，全员就寝并度过夜晚。", 'ko': "당신이 잠들면 모두 잠자리에 들고 밤이 지나갑니다."
}

for key in ["The night passes when", "Your sleep puts everyone to bed and passes the night.", "Everyone is asleep. The night passes."]:
 T.pop(key, None)
T["Sleep"] = dict(zip(LANGS, ["Sommeil", "Dormir", "Sono", "Sen", "Сон", "Uyku", "睡眠", "睡眠", "수면"]))
T["Wake up"] = dict(zip(LANGS, ["Se réveiller", "Despertarse", "Acordar", "Obudź się", "Проснуться", "Uyan", "起きる", "起床", "일어나기"]))
T["Give to {0}"] = dict(zip(LANGS, ["Donner à {0}", "Dar a {0}", "Dar a {0}", "Daj graczowi {0}", "Передать {0}", "{0} kişisine ver", "{0}に渡す", "给予 {0}", "{0}에게 주기"]))
T["Give"] = dict(zip(LANGS, ["Donner", "Dar", "Dar", "Daj", "Передать", "Ver", "渡す", "给予", "주기"]))
T["Some items could not be transferred."] = dict(zip(LANGS,["Certains objets n'ont pas pu être transférés.","No se pudieron transferir algunos objetos.","Não foi possível transferir alguns itens.","Nie udało się przekazać niektórych przedmiotów.","Некоторые предметы не удалось передать.","Bazı eşyalar aktarılamadı.","一部のアイテムを渡せませんでした。","部分物品未能转移。","일부 아이템을 전송하지 못했습니다."]))
T["Watching {0}'s scene"] = dict(zip(LANGS,["Scène de {0}","Viendo la escena de {0}","Assistindo à cena de {0}","Oglądanie sceny gracza {0}","Просмотр сцены игрока {0}","{0} oyuncusunun sahnesi izleniyor","{0}のシーンを視聴中","正在观看 {0} 的过场","{0}의 장면 시청 중"]))
T["Travel unavailable. A player is busy or teleporting is disabled."] = dict(zip(LANGS,["Voyage indisponible. Un joueur est occupé ou la téléportation est désactivée.","Viaje no disponible. Un jugador está ocupado o el teletransporte está desactivado.","Viagem indisponível. Um jogador está ocupado ou o teletransporte está desativado.","Podróż niedostępna. Gracz jest zajęty lub teleportacja jest wyłączona.","Перемещение недоступно. Игрок занят или телепортация отключена.","Yolculuk kullanılamıyor. Bir oyuncu meşgul veya ışınlanma kapalı.","移動できません。プレイヤーが操作中か、テレポートが無効です。","无法传送：玩家正忙或传送已禁用。","이동할 수 없습니다. 플레이어가 바쁘거나 순간이동이 비활성화되었습니다."]))
T["Waiting for the host to finish the item transfer."] = dict(zip(LANGS,["En attente du transfert d'objet par l'hôte.","Esperando a que el anfitrión complete la transferencia.","Aguardando o anfitrião concluir a transferência.","Oczekiwanie na zakończenie transferu przez hosta.","Ожидание завершения передачи предмета хостом.","Eşya aktarımını sunucunun bitirmesi bekleniyor.","ホストがアイテムの受け渡しを完了するのを待っています。","正在等待主机完成物品转移。","호스트가 아이템 전송을 마칠 때까지 기다리는 중입니다."]))
T["Unstuck: return home"] = dict(zip(LANGS, ["Débloquer : rentrer chez soi", "Desatascar: volver a casa", "Destravar: voltar para casa", "Odblokuj: wróć do domu", "Застряли: вернуться домой", "Kurtul: eve dön", "脱出：家に戻る", "脱困：返回家中", "탈출: 집으로 돌아가기"]))
T["Go to {0}"] = dict(zip(LANGS, ["Rejoindre {0}", "Ir a {0}", "Ir até {0}", "Przenieś się do {0}", "Переместиться к {0}", "{0} yanına git", "{0}に移動", "前往 {0}", "{0}에게 이동"]))
T["Bring {0} here"] = dict(zip(LANGS, ["Amener {0} ici", "Traer a {0} aquí", "Trazer {0} aqui", "Przywołaj {0}", "Переместить {0} сюда", "{0} kişisini buraya getir", "{0}を呼ぶ", "将 {0} 传送到此处", "{0} 데려오기"]))
T["Finish the scene, fight or sleep before travelling."] = dict(zip(LANGS, ["Terminez la scène, le combat ou le sommeil avant de voyager.", "Termina la escena, el combate o el sueño antes de viajar.", "Termine a cena, a luta ou o sono antes de viajar.", "Przed podróżą zakończ scenę, walkę lub sen.", "Завершите сцену, бой или сон перед перемещением.", "Yolculuktan önce sahneyi, savaşı veya uykuyu bitir.", "シーン、戦闘、睡眠が終わってから移動してください。", "请先结束过场、战斗或睡眠再传送。", "장면, 전투 또는 수면을 마친 뒤 이동하세요."]))
T["The scene owner stopped responding. Viewing released."] = dict(zip(LANGS, ["Le joueur de la scène ne répond plus. Visionnage terminé.", "El jugador de la escena dejó de responder. Se liberó la vista.", "O jogador da cena parou de responder. Visualização encerrada.", "Prowadzący scenę nie odpowiada. Oglądanie zakończone.", "Участник, запустивший сцену, не отвечает. Просмотр завершён.", "Sahneyi başlatan oyuncu yanıt vermiyor. İzleme sona erdi.", "シーンの開始者が応答しません。視聴を解除しました。", "过场发起者停止响应，已解除观看。", "장면 시작 플레이어가 응답하지 않아 시청을 종료했습니다."]))
T["Host recovery"] = dict(zip(LANGS, ["Récupération de l’hôte", "Recuperación del anfitrión", "Recuperação do anfitrião", "Odzyskiwanie hosta", "Восстановление хоста", "Sunucu kurtarma", "ホストの復旧", "主机恢复", "호스트 복구"]))
T["Export diagnostics"] = dict(zip(LANGS, ["Exporter le diagnostic", "Exportar diagnóstico", "Exportar diagnóstico", "Eksportuj diagnostykę", "Экспорт диагностики", "Tanılamayı dışa aktar", "診断をエクスポート", "导出诊断", "진단 내보내기"]))
row("Save world", "Sauvegarder le monde", "Guardar el mundo", "Salvar o mundo", "Zapisz świat", "Сохранить мир", "Dünyayı kaydet", "ワールドを保存", "保存世界", "월드 저장")
row("No host save slot is available.", "Aucun emplacement de sauvegarde n’est disponible pour l’hôte.", "No hay una ranura de guardado disponible para el anfitrión.", "Não há um espaço de salvamento disponível para o anfitrião.", "Brak dostępnego miejsca na zapis hosta.", "Нет доступной ячейки сохранения хоста.", "Sunucunun kayıt yuvası kullanılamıyor.", "ホストのセーブスロットがありません。", "主机没有可用的存档栏位。", "호스트의 저장 슬롯을 사용할 수 없습니다.")
row("Wait for the current scene or transition to finish before saving.", "Attendez la fin de la scène ou de la transition avant de sauvegarder.", "Espera a que termine la escena o la transición antes de guardar.", "Aguarde a cena ou a transição terminar antes de salvar.", "Przed zapisaniem poczekaj na zakończenie sceny lub przejścia.", "Дождись завершения сцены или перехода перед сохранением.", "Kaydetmeden önce sahnenin veya geçişin bitmesini bekle.", "シーンや切り替えが終わってから保存してください。", "请等待当前剧情或场景切换结束后再保存。", "현재 장면이나 전환이 끝난 후 저장하세요.")
row("World saved. Use {0} to resume hosting.", "Monde sauvegardé. Choisis « {0} » pour reprendre l’hébergement.", "Mundo guardado. Elige «{0}» para volver a alojarlo.", "Mundo salvo. Selecione «{0}» para voltar a hospedar.", "Świat zapisany. Wybierz „{0}”, aby ponownie go hostować.", "Мир сохранён. Выбери «{0}», чтобы снова открыть его для друзей.", "Dünya kaydedildi. Tekrar ev sahipliği yapmak için “{0}” seçeneğini kullan.", "ワールドを保存しました。「{0}」でホストを再開できます。", "世界已保存。选择“{0}”即可恢复主持。", "월드를 저장했습니다. ‘{0}’을 선택해 호스팅을 재개하세요.")
row("Could not save the world. Check disk space and save-folder permissions.", "Impossible de sauvegarder le monde. Vérifiez l’espace disque et les droits du dossier de sauvegarde.", "No se pudo guardar el mundo. Comprueba el espacio en disco y los permisos de la carpeta de guardado.", "Não foi possível salvar o mundo. Verifique o espaço em disco e as permissões da pasta de salvamento.", "Nie udało się zapisać świata. Sprawdź miejsce na dysku i uprawnienia do folderu zapisu.", "Не удалось сохранить мир. Проверь свободное место и права доступа к папке сохранений.", "Dünya kaydedilemedi. Disk alanını ve kayıt klasörü izinlerini kontrol et.", "ワールドを保存できませんでした。空き容量とセーブフォルダーの権限を確認してください。", "无法保存世界。请检查磁盘空间和存档文件夹权限。", "월드를 저장하지 못했습니다. 디스크 공간과 저장 폴더 권한을 확인하세요.")
T["No shared scene"] = dict(zip(LANGS, ["Aucune scène partagée", "No hay escena compartida", "Nenhuma cena compartilhada", "Brak wspólnej sceny", "Нет общей сцены", "Paylaşılan sahne yok", "共有シーンなし", "没有共享过场", "공유 장면 없음"]))
T["Scene controller: {0}"] = dict(zip(LANGS, ["Contrôle de la scène : {0}", "Control de la escena: {0}", "Controle da cena: {0}", "Prowadzący scenę: {0}", "Управляет сценой: {0}", "Sahneyi yöneten: {0}", "シーンの操作：{0}", "过场控制者：{0}", "장면 제어: {0}"]))
T["{0}: {1}"] = dict(zip(LANGS, ["{0} : {1}", "{0}: {1}", "{0}: {1}", "{0}: {1}", "{0}: {1}", "{0}: {1}", "{0}：{1}", "{0}：{1}", "{0}: {1}"]))
T["Connected"] = dict(zip(LANGS, ["Connecté", "Conectado", "Conectado", "Połączono", "Подключён", "Bağlı", "接続済み", "已连接", "연결됨"]))
T["Joining or loading"] = dict(zip(LANGS, ["Connexion ou chargement", "Conectando o cargando", "Entrando ou carregando", "Dołączanie lub wczytywanie", "Подключение или загрузка", "Katılıyor veya yükleniyor", "参加または読み込み中", "正在加入或加载", "참가 또는 로딩 중"]))
T["Waiting for item receipts: {0}"] = dict(zip(LANGS, ["Confirmation d’objets en attente : {0}", "Esperando confirmación de objetos: {0}", "Aguardando confirmação de itens: {0}", "Oczekiwanie na potwierdzenie przedmiotów: {0}", "Ожидание подтверждения предметов: {0}", "Eşya onayı bekleniyor: {0}", "アイテムの受領確認待ち：{0}", "等待物品接收确认：{0}", "아이템 수령 확인 대기: {0}"]))
T["Waiting for battle entry: {0}"] = dict(zip(LANGS, ["Entrée au combat en attente : {0}", "Esperando entrada al combate: {0}", "Aguardando entrada na batalha: {0}", "Oczekiwanie na wejście do walki: {0}", "Ожидание входа в бой: {0}", "Savaşa giriş bekleniyor: {0}", "戦闘への参加待ち：{0}", "等待进入战斗：{0}", "전투 입장 대기: {0}"]))
T["Waiting for sleep: {0}"] = dict(zip(LANGS, ["Sommeil en attente : {0}", "Esperando que duerman: {0}", "Aguardando dormir: {0}", "Oczekiwanie na sen: {0}", "Ожидание сна: {0}", "Uyku bekleniyor: {0}", "就寝待ち：{0}", "等待入睡：{0}", "취침 대기: {0}"]))
T["Waiting for energy: {0}"] = dict(zip(LANGS, ["Énergie en attente : {0}", "Esperando recuperar energía: {0}", "Aguardando recuperar energia: {0}", "Oczekiwanie na energię: {0}", "Ожидание восстановления энергии: {0}", "Enerji bekleniyor: {0}", "体力の回復待ち：{0}", "等待能量恢复：{0}", "에너지 회복 대기: {0}"]))
T["No pending operations"] = dict(zip(LANGS, ["Aucune opération en attente", "No hay operaciones pendientes", "Nenhuma operação pendente", "Brak oczekujących operacji", "Нет ожидающих операций", "Bekleyen işlem yok", "保留中の処理なし", "没有待处理操作", "대기 중인 작업 없음"]))
T["Release my scene view"] = dict(zip(LANGS, ["Libérer ma vue de scène", "Liberar mi vista de la escena", "Liberar minha visualização da cena", "Odblokuj mój widok sceny", "Освободить мой просмотр сцены", "Sahne izlememi serbest bırak", "自分のシーン視聴を解除", "解除我的过场观看", "내 장면 시청 해제"]))
T["Diagnostics saved: {0}"] = dict(zip(LANGS, ["Diagnostic enregistré : {0}", "Diagnóstico guardado: {0}", "Diagnóstico salvo: {0}", "Zapisano diagnostykę: {0}", "Диагностика сохранена: {0}", "Tanılama kaydedildi: {0}", "診断を保存しました：{0}", "诊断已保存：{0}", "진단 저장됨: {0}"]))
T["Could not export diagnostics: {0}"] = dict(zip(LANGS, ["Impossible d’exporter le diagnostic : {0}", "No se pudo exportar el diagnóstico: {0}", "Não foi possível exportar o diagnóstico: {0}", "Nie można wyeksportować diagnostyki: {0}", "Не удалось экспортировать диагностику: {0}", "Tanılama dışa aktarılamadı: {0}", "診断をエクスポートできませんでした：{0}", "无法导出诊断：{0}", "진단을 내보내지 못했습니다: {0}"]))
T["Sending world to {0}: {1}%"] = dict(zip(LANGS, ["Envoi du monde à {0} : {1}%", "Enviando mundo a {0}: {1}%", "Enviando mundo para {0}: {1}%", "Wysyłanie świata do {0}: {1}%", "Отправка мира игроку {0}: {1}%", "Dünya {0} için gönderiliyor: %{1}", "{0}にワールドを送信中：{1}%", "正在向 {0} 发送世界：{1}%", "{0}에게 월드 전송 중: {1}%"]))
T["Shared rest starts when"] = dict(zip(LANGS, ["Le repos commun commence quand", "El descanso conjunto empieza cuando", "O descanso conjunto começa quando", "Wspólny odpoczynek zaczyna się, gdy", "Совместный отдых начинается, когда", "Ortak dinlenme şu durumda başlar", "全員の休息を開始する条件", "共同休息开始条件", "함께 쉬기 시작하는 조건"]))
T["Your sleep puts everyone to bed until energy is full."] = dict(zip(LANGS, ["Votre sommeil couche tout le monde jusqu’à récupération complète.", "Al dormir, todos se acuestan hasta recuperar toda la energía.", "Quando você dorme, todos se deitam até recuperar toda a energia.", "Twój sen kładzie wszystkich do łóżka do pełnego odzyskania energii.", "Когда вы ложитесь, все спят до полного восстановления энергии.", "Uyuduğunda herkes enerjisi dolana kadar yatağa girer.", "あなたが眠ると全員が体力を回復するまで就寝します。", "你入睡后，全员就寝直到能量恢复。", "당신이 잠들면 모두 에너지가 찰 때까지 잠자리에 듭니다."]))
T["Everyone is asleep. Resting until energy is full."] = dict(zip(LANGS, ["Tout le monde dort jusqu’à récupération complète.", "Todos duermen hasta recuperar toda la energía.", "Todos dormem até recuperar toda a energia.", "Wszyscy śpią do pełnego odzyskania energii.", "Все спят до полного восстановления энергии.", "Herkes uyuyor. Enerji dolana kadar dinleniliyor.", "全員が就寝中です。体力が満タンになるまで休息します。", "全员已入睡，休息至能量恢复。", "모두 잠들었습니다. 에너지가 찰 때까지 쉽니다."]))
row("{0} ({1} s)", "{0} ({1} s)", "{0} ({1} s)", "{0} ({1} s)", "{0} ({1} s)", "{0} ({1} с)", "{0} ({1} sn)", "{0}（{1}秒）", "{0}（{1} 秒）", "{0} ({1}초)")
row("Queue position {0}", "Position {0} dans la file", "Posición {0} en la cola", "Posição {0} na fila", "Pozycja w kolejce: {0}", "Место в очереди: {0}", "Sıra konumu {0}", "待ち順 {0}", "排队位置 {0}", "대기 순번 {0}")
row("Open diagnostics folder", "Ouvrir le dossier des diagnostics", "Abrir carpeta de diagnóstico", "Abrir pasta de diagnóstico", "Otwórz folder diagnostyki", "Открыть папку диагностики", "Tanılama klasörünü aç", "診断フォルダーを開く", "打开诊断文件夹", "진단 폴더 열기")
row("Could not open the diagnostics folder: {0}", "Impossible d’ouvrir le dossier des diagnostics : {0}", "No se pudo abrir la carpeta de diagnóstico: {0}", "Não foi possível abrir a pasta de diagnóstico: {0}", "Nie udało się otworzyć folderu diagnostyki: {0}", "Не удалось открыть папку диагностики: {0}", "Tanılama klasörü açılamadı: {0}", "診断フォルダーを開けませんでした：{0}", "无法打开诊断文件夹：{0}", "진단 폴더를 열지 못했습니다: {0}")
row("Copy report path", "Copier le chemin du rapport", "Copiar ruta del informe", "Copiar caminho do relatório", "Kopiuj ścieżkę raportu", "Скопировать путь к отчёту", "Rapor yolunu kopyala", "レポートのパスをコピー", "复制报告路径", "보고서 경로 복사")
row("Report path copied.", "Chemin du rapport copié.", "Ruta del informe copiada.", "Caminho do relatório copiado.", "Skopiowano ścieżkę raportu.", "Путь к отчёту скопирован.", "Rapor yolu kopyalandı.", "レポートのパスをコピーしました。", "报告路径已复制。", "보고서 경로를 복사했습니다.")
row("Waiting for a world copy. Queue position {0}.", "Copie du monde en attente. Position {0} dans la file.", "Esperando una copia del mundo. Posición {0} en la cola.", "Aguardando uma cópia do mundo. Posição {0} na fila.", "Oczekiwanie na kopię świata. Pozycja w kolejce: {0}.", "Ожидание копии мира. Место в очереди: {0}.", "Dünya kopyası bekleniyor. Sıra konumu {0}.", "ワールドのコピー待ちです。待ち順 {0}。", "正在等待世界副本。排队位置 {0}。", "월드 사본 대기 중입니다. 대기 순번 {0}번입니다.")
row("Checking the transfer outcome with the host…", "Vérification du transfert auprès de l’hôte…", "Consultando el resultado de la transferencia con el anfitrión…", "Verificando o resultado da transferência com o anfitrião…", "Sprawdzanie wyniku przekazania u hosta…", "Проверка результата передачи у хоста…", "Aktarım sonucu sunucudan kontrol ediliyor…", "ホストに受け渡しの結果を確認中…", "正在向主机确认转移结果…", "호스트에게 전송 결과 확인 중…")
row("The host cancelled the unfinished transfer.", "L’hôte a annulé le transfert inachevé.", "El anfitrión canceló la transferencia pendiente.", "O anfitrião cancelou a transferência pendente.", "Host anulował niedokończone przekazanie.", "Хост отменил незавершённую передачу.", "Sunucu tamamlanmamış aktarımı iptal etti.", "ホストが未完了の受け渡しを取り消しました。", "主机已取消未完成的转移。", "호스트가 완료되지 않은 전송을 취소했습니다.")

row("Could not change the garden bed. Your supplies were kept.",
    "Impossible de modifier la parcelle. Vous avez gardé vos fournitures.",
    "No se pudo modificar el bancal. Conservaste tus suministros.",
    "Não foi possível alterar o canteiro. Seus suprimentos foram mantidos.",
    "Nie udało się zmienić grządki. Zachowano twoje zapasy.",
    "Не удалось изменить грядку. Ваши припасы сохранены.",
    "Bahçe yatağı değiştirilemedi. Malzemelerin sende kaldı.",
    "畑を変更できませんでした。資材は消費されていません。",
    "无法更改种植床。你的物资没有消耗。",
    "텃밭을 변경할 수 없습니다. 재료는 그대로 보관됩니다.",
)

# Host world settings
row("Someone caught the last fish here.", "Le dernier poisson a été pêché.", "Alguien pescó el último pez.", "Alguém pescou o último peixe.", "Ktoś złowił ostatnią rybę.", "Кто-то поймал последнюю рыбу.", "Son balığı biri yakaladı.", "ここの最後の魚は釣られました。", "这里最后一条鱼已被钓走。", "이곳의 마지막 물고기가 잡혔습니다.")
row("That fish is no longer available.", "Ce poisson n’est plus disponible.", "Ese pez ya no está disponible.", "Esse peixe não está mais disponível.", "Ta ryba nie jest już dostępna.", "Эта рыба больше недоступна.", "Bu balık artık yok.", "この魚はもういません。", "这条鱼已无法钓取。", "이 물고기는 이제 잡을 수 없습니다.")
row("World settings", "Paramètres du monde", "Ajustes del mundo", "Configurações do mundo", "Ustawienia świata", "Настройки мира", "Dünya ayarları", "ワールド設定", "世界设置", "월드 설정")
row("World rules", "Règles du monde", "Reglas del mundo", "Regras do mundo", "Zasady świata", "Правила мира", "Dünya kuralları", "ワールドルール", "世界规则", "월드 규칙")
row("Could not save world settings.", "Échec de l’enregistrement des paramètres du monde.", "No se pudieron guardar los ajustes del mundo.", "Não foi possível salvar as configurações do mundo.", "Nie udało się zapisać ustawień świata.", "Не удалось сохранить настройки мира.", "Dünya ayarları kaydedilemedi.", "ワールド設定を保存できませんでした。", "无法保存世界设置。", "월드 설정을 저장하지 못했습니다.")
row("Defaults for worlds without their own settings.", "Valeurs par défaut pour les mondes sans réglages propres.", "Valores para mundos sin ajustes propios.", "Padrões para mundos sem ajustes próprios.", "Domyślne ustawienia dla światów bez własnej konfiguracji.", "Значения для миров без собственных настроек.", "Kendi ayarı olmayan dünyalar için varsayılanlar.", "個別設定のないワールドに使う初期値です。", "适用于未单独设置的世界。", "별도 설정이 없는 월드의 기본값입니다.")
row("These rules are set by the host.", "Ces règles sont définies par l’hôte.", "El anfitrión define estas reglas.", "O anfitrião define estas regras.", "Te zasady ustala host.", "Правила задаёт ведущий.", "Bu kuralları sunucu belirler.", "ホストがルールを設定します。", "这些规则由主机设置。", "호스트가 규칙을 설정합니다.")
row("Changes are saved for this world.", "Les modifications sont enregistrées pour ce monde.", "Los cambios se guardan en este mundo.", "As mudanças são salvas neste mundo.", "Zmiany są zapisywane dla tego świata.", "Изменения сохраняются для этого мира.", "Değişiklikler bu dünya için kaydedilir.", "変更はこのワールドに保存されます。", "更改仅保存到当前世界。", "변경 사항은 이 월드에 저장됩니다.")
row("Resources", "Ressources", "Recursos", "Recursos", "Zasoby", "Ресурсы", "Kaynaklar", "資源", "资源", "자원")
row("Pacing", "Rythme", "Ritmo", "Ritmo", "Tempo", "Темп", "Tempo", "進行速度", "节奏", "진행 속도")
row("Party", "Groupe", "Grupo", "Grupo", "Drużyna", "Группа", "Grup", "パーティー", "队伍", "파티")
row("Fish per species per spot", "Poissons par espèce et par lieu", "Peces por especie y lugar", "Peixes por espécie e local", "Ryby na gatunek i łowisko", "Рыб каждого вида на водоём", "Nokta başına tür başına balık", "釣り場・魚種ごとの上限", "每个钓点的单种鱼上限", "낚시터 어종별 최대 마릿수")
row("Fish refill interval (game hours)", "Intervalle de repeuplement (heures en jeu)", "Reposición de peces (horas de juego)", "Reposição de peixes (horas de jogo)", "Odnowa ryb (godziny gry)", "Пополнение рыбы (игровые часы)", "Balık yenilenmesi (oyun saati)", "魚の補充間隔（ゲーム内時間）", "鱼群补充间隔（游戏小时）", "물고기 보충 간격(게임 시간)")
row("Beehive refill interval (minutes)", "Recharge des ruches (minutes)", "Reposición de colmenas (minutos)", "Reposição de colmeias (minutos)", "Czas odnowy uli (minuty)", "Пополнение ульев (минуты)", "Arı kovanı dolum süresi (dakika)", "養蜂箱の補充間隔（分）", "蜂箱补充间隔（分钟）", "벌통 보충 간격(분)")
row("Fish added per refill", "Poissons ajoutés par repeuplement", "Peces añadidos por reposición", "Peixes por reposição", "Ryby na odnowę", "Рыб за пополнение", "Yenilemede eklenen balık", "一度に補充する魚の数", "每次补充的鱼数", "보충당 추가 마릿수")
row("Mushroom regrowth (days)", "Repousse des champignons (jours)", "Rebrote de setas (días)", "Cogumelos voltam em (dias)", "Odrost grzybów (dni)", "Рост грибов (дни)", "Mantar yenilenmesi (gün)", "キノコの再生（日）", "蘑菇再生（天）", "버섯 재생(일)")
row("Berry regrowth (days)", "Repousse des baies (jours)", "Rebrote de bayas (días)", "Frutas silvestres voltam em (dias)", "Odrost jagód (dni)", "Рост ягод (дни)", "Meyve yenilenmesi (gün)", "ベリーの再生（日）", "浆果再生（天）", "열매 재생(일)")
row("Herb regrowth (days)", "Repousse des herbes (jours)", "Rebrote de hierbas (días)", "Ervas voltam em (dias)", "Odrost ziół (dni)", "Рост трав (дни)", "Ot yenilenmesi (gün)", "薬草の再生（日）", "草药再生（天）", "약초 재생(일)")
row("Starter iron respawn (days)", "Retour du fer de départ (jours)", "Reaparición del hierro inicial (días)", "Retorno do ferro inicial (dias)", "Odnowa żelaza na starcie (dni)", "Восстановление стартового железа (дни)", "Başlangıç demiri yenilenmesi (gün)", "開始エリアの鉄鉱石再出現（日）", "起始区铁矿再生（天）", "시작 지역 철광석 재생(일)")
row("Ore per starter iron deposit", "Minerai par gisement de fer initial", "Mineral por veta inicial de hierro", "Minério por veio inicial de ferro", "Ruda na początkowe złoże", "Руда со стартовой жилы", "Başlangıç demir yatağı başına cevher", "開始エリアの鉱床あたりの鉄鉱石", "起始区每个铁矿点的产量", "시작 지역 철광맥당 광석")
row("Tree regrowth (days)", "Repousse des arbres (jours)", "Rebrote de árboles (días)", "Árvores voltam em (dias)", "Odrost drzew (dni)", "Рост деревьев (дни)", "Ağaç yenilenmesi (gün)", "木の再生（日）", "树木再生（天）", "나무 재생(일)")
row("Stone respawn (days)", "Retour des pierres (jours)", "Reaparición de piedra (días)", "Retorno das pedras (dias)", "Odnowa kamienia (dni)", "Восстановление камня (дни)", "Taş yenilenmesi (gün)", "石の再出現（日）", "石料再生（天）", "돌 재생(일)")
row("Clay respawn (days)", "Retour de l’argile (jours)", "Reaparición de arcilla (días)", "Retorno da argila (dias)", "Odnowa gliny (dni)", "Восстановление глины (дни)", "Kil yenilenmesi (gün)", "粘土の再出現（日）", "黏土再生（天）", "점토 재생(일)")
row("Gathering yield", "Rendement de la collecte", "Rendimiento de recolección", "Rendimento da coleta", "Wydajność zbierania", "Выход при сборе", "Toplama verimi", "採集量", "采集产量", "채집 수확량")
row("Crop growth speed", "Vitesse de croissance", "Velocidad de crecimiento", "Velocidade de crescimento", "Tempo wzrostu upraw", "Скорость роста культур", "Ekin büyüme hızı", "作物の成長速度", "作物生长速度", "작물 성장 속도")
row("Timed crafting speed", "Vitesse de fabrication automatique", "Velocidad de fabricación automática", "Velocidade de produção automática", "Tempo automatycznej produkcji", "Скорость автоматического ремесла", "Süreli üretim hızı", "自動製作速度", "自动制作速度", "자동 제작 속도")
row("Manual crafting speed", "Vitesse de fabrication manuelle", "Velocidad de fabricación manual", "Velocidade de produção manual", "Tempo ręcznej produkcji", "Скорость ручного ремесла", "Elle üretim hızı", "手作業の製作速度", "手动制作速度", "수동 제작 속도")
row("Work energy cost", "Coût énergétique du travail", "Coste de energía al trabajar", "Custo de energia do trabalho", "Koszt energii przy pracy", "Затраты энергии на работу", "Çalışma enerjisi maliyeti", "作業のエネルギー消費", "工作能量消耗", "작업 에너지 소모량")
row("On", "Activé", "Activado", "Ativado", "Wł.", "Вкл.", "Açık", "オン", "开启", "켜짐")
row("Off", "Désactivé", "Desactivado", "Desativado", "Wył.", "Выкл.", "Kapalı", "オフ", "关闭", "꺼짐")
row("Guest teleport to party members", "Téléportation des invités vers le groupe", "Invitados se teletransportan al grupo", "Convidados podem ir ao grupo", "Teleportacja gości do drużyny", "Телепортация гостей к группе", "Misafirler gruba ışınlanabilir", "ゲストが仲間にテレポート", "允许访客传送到队友", "게스트의 파티원 순간이동")
row("Shared money and tech points", "Argent et points techniques communs", "Dinero y puntos de tecnología compartidos", "Dinheiro e pontos de tecnologia compartilhados", "Wspólne pieniądze i punkty techniki", "Общие деньги и тех. очки", "Ortak para ve teknoloji puanları", "お金と技術ポイントを共有", "共享金钱和科技点", "돈과 기술 점수 공유")
row("Guests can use Go to from the Co-op pause menu when both players are free of cutscenes, combat, and sleep.",
    "Les invités peuvent rejoindre un joueur depuis le menu Coop en pause quand aucun des deux n’est en cinématique, en combat ou endormi.",
    "Los invitados pueden usar Ir a un jugador en el menú de pausa Cooperativo si ninguno está en una cinemática, combatiendo o durmiendo.",
    "Convidados podem usar Ir até no menu de pausa Cooperativo quando nenhum dos dois estiver em uma cena, em combate ou dormindo.",
    "Goście mogą użyć opcji Przenieś się do w menu pauzy Kooperacja, gdy żaden z graczy nie ogląda sceny, nie walczy ani nie śpi.",
    "Гости могут перейти к другому игроку через меню совместной игры на паузе, когда оба вне сцен, боя и сна.",
    "İki oyuncu da sahnede, savaşta veya uykuda değilse misafirler Eşli oyun duraklatma menüsünden oyuncunun yanına gidebilir.",
    "両方のプレイヤーがイベント中、戦闘中、睡眠中でなければ、ゲストは協力プレイのポーズメニューから仲間の場所に移動できます。",
    "双方均未处于过场、战斗或睡眠时，访客可以在合作暂停菜单中使用前往队友的功能。",
    "두 플레이어 모두 컷신, 전투, 수면 중이 아닐 때 게스트는 협동 일시 정지 메뉴에서 다른 플레이어에게 이동할 수 있습니다.")
row("Separate balances are coming soon.", "Les soldes individuels arrivent bientôt.", "Los saldos individuales estarán disponibles pronto.",
    "Saldos individuais estarão disponíveis em breve.", "Oddzielne salda pojawią się wkrótce.", "Раздельные балансы появятся позже.",
    "Ayrı bakiyeler yakında geliyor.", "個別の残高は今後追加されます。", "独立余额即将推出。", "개인 잔액은 곧 제공됩니다.")
row("Default ({0})", "Par défaut ({0})", "Predeterminado ({0})", "Padrão ({0})", "Domyślne ({0})", "По умолчанию ({0})", "Varsayılan ({0})", "デフォルト（{0}）", "默认（{0}）", "기본값 ({0})")
row("varies", "variable", "varía", "varia", "zmienna", "зависит", "değişir", "変動", "不固定", "가변")

row("{0} of {1} asleep", "{0} sur {1} dorment", "{0} de {1} durmiendo", "{0} de {1} dormindo", "Śpi {0} z {1}", "Спят {0} из {1}", "{1} kişiden {0} kişi uyuyor", "{1}人中{0}人が就寝中", "{1} 人中有 {0} 人已入睡", "{1}명 중 {0}명 수면 중")
row("Waiting for {0}", "En attente de {0}", "Esperando a {0}", "Aguardando {0}", "Czekamy na {0}", "Ожидание {0}", "{0} bekleniyor", "{0}を待っています", "正在等待 {0}", "{0} 대기 중")
row("Restoring energy for {0}", "Énergie en cours de récupération pour {0}", "Recuperando energía de {0}", "Recuperando a energia de {0}", "Odnawianie energii u {0}", "Восстанавливается энергия у {0}", "{0} enerji topluyor", "{0}のエネルギー回復中", "正在恢复 {0} 的体力", "{0}의 기력 회복 중")
row("Save and quit", "Sauvegarder et quitter", "Guardar y salir", "Salvar e sair", "Zapisz i wyjdź", "Сохранить и выйти", "Kaydet ve çık", "セーブして終了", "保存并退出", "저장 후 나가기")
row("Save the world and return to the main menu? Everyone will disconnect.", "Sauvegarder le monde et revenir au menu principal ? Tout le monde sera déconnecté.", "¿Guardar el mundo y volver al menú principal? Todos se desconectarán.", "Salvar o mundo e voltar ao menu principal? Todos serão desconectados.", "Zapisać świat i wrócić do menu głównego? Wszyscy zostaną rozłączeni.", "Сохранить мир и вернуться в главное меню? Все игроки отключатся.", "Dünya kaydedilsin ve ana menüye dönülsün mü? Herkesin bağlantısı kesilecek.", "ワールドを保存してメインメニューに戻りますか？全員の接続が切れます。", "保存世界并返回主菜单？所有玩家都将断开连接。", "월드를 저장하고 메인 메뉴로 돌아갈까요? 모두의 연결이 끊어집니다.")
row("Last save time unavailable", "Heure de la dernière sauvegarde indisponible", "Hora del último guardado no disponible", "Hora do último salvamento indisponível", "Brak czasu ostatniego zapisu", "Время последнего сохранения неизвестно", "Son kayıt zamanı bilinmiyor", "最終セーブ時刻は不明です", "无法获取上次保存时间", "마지막 저장 시간을 알 수 없음")
row("World saved just now", "Monde sauvegardé à l’instant", "Mundo guardado ahora mismo", "Mundo salvo agora", "Zapisano świat przed chwilą", "Мир только что сохранён", "Dünya az önce kaydedildi", "ワールドをたった今保存", "世界刚刚保存", "방금 월드 저장됨")
row("World saved {0} min ago", "Monde sauvegardé il y a {0} min", "Mundo guardado hace {0} min", "Mundo salvo há {0} min", "Zapisano świat {0} min temu", "Мир сохранён {0} мин назад", "Dünya {0} dk önce kaydedildi", "{0}分前にワールドを保存", "世界保存于 {0} 分钟前", "{0}분 전에 월드 저장됨")
row("World saved {0} h ago", "Monde sauvegardé il y a {0} h", "Mundo guardado hace {0} h", "Mundo salvo há {0} h", "Zapisano świat {0} godz. temu", "Мир сохранён {0} ч назад", "Dünya {0} sa önce kaydedildi", "{0}時間前にワールドを保存", "世界保存于 {0} 小时前", "{0}시간 전에 월드 저장됨")
row("World saved {0} d ago", "Monde sauvegardé il y a {0} j", "Mundo guardado hace {0} d", "Mundo salvo há {0} d", "Zapisano świat {0} dni temu", "Мир сохранён {0} дн. назад", "Dünya {0} gün önce kaydedildi", "{0}日前にワールドを保存", "世界保存于 {0} 天前", "{0}일 전에 월드 저장됨")
row("Player", "Joueur", "Jugador", "Jogador", "Gracz", "Игрок", "Oyuncu", "プレイヤー", "玩家", "플레이어")
row("Inventory slots ({0})", "Emplacements d’inventaire ({0})", "Casillas de inventario ({0})", "Espaços do inventário ({0})", "Miejsca w ekwipunku ({0})", "Ячейки инвентаря ({0})", "Envanter yuvası ({0})", "持ち物スロット（{0}）", "背包栏位（{0}）", "인벤토리 칸 ({0})")
row("Apply", "Appliquer", "Aplicar", "Aplicar", "Zastosuj", "Применить", "Uygula", "適用", "应用", "적용")
row("Shrinking waits for occupied slots to empty.", "La taille diminue lorsque les cases occupées se libèrent.", "El tamaño se reduce cuando se liberan las casillas ocupadas.", "O tamanho diminui quando os espaços ocupados são liberados.", "Ekwipunek zmniejsza się po zwolnieniu zajętych miejsc.", "Инвентарь уменьшится после освобождения занятых ячеек.", "Dolu yuvalar boşalınca envanter küçülür.", "使用中のスロットが空くと持ち物欄が縮みます。", "占用的栏位腾空后，背包才会缩小。", "사용 중인 칸이 비면 인벤토리가 줄어듭니다.")
row("Shift-to-run speed", "Vitesse de sprint (Maj)", "Velocidad de carrera (Mayús)", "Velocidade de corrida (Shift)", "Prędkość sprintu (Shift)", "Скорость бега (Shift)", "Koşma hızı (Shift)", "ダッシュ速度（Shift）", "奔跑速度（Shift）", "달리기 속도(Shift)")
row("Item stack limits", "Limites de pile", "Límites de apilado", "Limites de pilha", "Limity stosów", "Лимиты стопок", "Yığın sınırları", "アイテムのスタック上限", "物品堆叠上限", "아이템 스택 한도")
row("Stack multiplier", "Multiplicateur de pile", "Multiplicador de apilado", "Multiplicador de pilha", "Mnożnik stosu", "Множитель стопок", "Yığın çarpanı", "スタック倍率", "堆叠倍率", "스택 배율")
row("Fixed stack limit (1–{0})", "Limite de pile fixe (1–{0})", "Límite fijo de apilado (1–{0})", "Limite fixo de pilha (1–{0})", "Stały limit stosu (1–{0})", "Единый лимит стопок (1–{0})", "Sabit yığın sınırı (1–{0})", "固定スタック上限（1～{0}）", "固定堆叠上限（1–{0}）", "고정 스택 한도(1~{0})")
row("Apply amount to all", "Appliquer à toutes les piles", "Aplicar límite a todo", "Aplicar limite a todos", "Ustaw limit dla wszystkich", "Установить для всех", "Sınırı tümüne uygula", "上限をすべてに適用", "将上限应用到全部", "모두에 한도 적용")
row("Apply to all", "Appliquer à tous", "Aplicar a todo", "Aplicar a todos", "Zastosuj do wszystkich", "Применить ко всем", "Tümüne uygula", "すべてに適用", "全部应用", "모두 적용")
row("Multiplies the default limit of every editable item.", "Multiplie la limite par défaut de chaque objet modifiable.", "Multiplica el límite predeterminado de cada objeto editable.", "Multiplica o limite padrão de cada item editável.", "Mnoży domyślny limit każdego edytowalnego przedmiotu.", "Умножает стандартный лимит каждого изменяемого предмета.", "Düzenlenebilir her eşyanın varsayılan sınırını çarpar.", "変更できる全アイテムのデフォルト上限に倍率を適用します。", "将所有可编辑物品的默认上限乘以所选倍率。", "수정 가능한 모든 아이템의 기본 한도에 배율을 적용합니다.")
row("Find an item", "Rechercher un objet", "Buscar un objeto", "Buscar um item", "Znajdź przedmiot", "Найти предмет", "Eşya bul", "アイテムを検索", "查找物品", "아이템 찾기")
row("No matching items.", "Aucun objet trouvé.", "No se encontraron objetos.", "Nenhum item encontrado.", "Brak pasujących przedmiotów.", "Ничего не найдено.", "Eşleşen eşya yok.", "該当するアイテムはありません。", "没有匹配的物品。", "일치하는 아이템이 없습니다.")

row("Control help", "Aide aux commandes", "Ayuda de controles", "Ajuda dos controles", "Pomoc sterowania", "Помощь с управлением", "Kontrol yardımı", "操作ヘルプ", "操作帮助", "조작 도움말")
row("Waiting for the area to load.", "Chargement de la zone.", "Cargando la zona.", "Carregando a área.", "Wczytywanie obszaru.", "Загрузка области.", "Bölge yükleniyor.", "エリアを読み込み中です。", "正在加载区域。", "지역을 불러오는 중입니다.")
row("Waiting to respawn.", "En attente de réapparition.", "Esperando reaparecer.", "Aguardando renascer.", "Oczekiwanie na odrodzenie.", "Ожидание возрождения.", "Yeniden doğmayı bekliyor.", "復活を待っています。", "正在等待重生。", "부활을 기다리는 중입니다.")
row("You are watching a shared scene.", "Vous regardez une scène partagée.", "Estás viendo una escena compartida.", "Você está assistindo a uma cena compartilhada.", "Oglądasz wspólną scenę.", "Вы смотрите общую сцену.", "Paylaşılan bir sahne izliyorsun.", "共有シーンを再生中です。", "你正在观看共享剧情。", "공유 장면을 보는 중입니다.")
row("A conversation or cutscene has control.", "Une conversation ou une cinématique contrôle le personnage.", "Un diálogo o una cinemática controla al personaje.", "Uma conversa ou cena controla o personagem.", "Rozmowa lub przerywnik przejął sterowanie.", "Управление занято разговором или сценой.", "Bir konuşma veya ara sahne kontrolü devraldı.", "会話またはカットシーン中です。", "对话或过场动画正在控制角色。", "대화나 컷신이 조작을 제어 중입니다.")
row("You are sleeping.", "Vous dormez.", "Estás durmiendo.", "Você está dormindo.", "Śpisz.", "Вы спите.", "Uyuyorsun.", "就寝中です。", "你正在睡觉。", "잠자는 중입니다.")
row("You are resting.", "Vous vous reposez.", "Estás descansando.", "Você está descansando.", "Odpoczywasz.", "Вы отдыхаете.", "Dinleniyorsun.", "休憩中です。", "你正在休息。", "휴식 중입니다.")
row("Close the open window or resume the game.", "Fermez la fenêtre ou reprenez la partie.", "Cierra la ventana o reanuda la partida.", "Feche a janela ou retome o jogo.", "Zamknij okno lub wznów grę.", "Закройте окно или продолжите игру.", "Pencereyi kapat veya oyuna dön.", "ウィンドウを閉じるか、ゲームを再開してください。", "关闭窗口或继续游戏。", "창을 닫거나 게임을 재개하세요.")
row("Fishing has control.", "La pêche contrôle le personnage.", "La pesca controla al personaje.", "A pesca controla o personagem.", "Łowienie przejęło sterowanie.", "Управление занято рыбалкой.", "Balık tutma kontrolü devraldı.", "釣りの操作中です。", "钓鱼正在控制角色。", "낚시가 조작을 제어 중입니다.")
row("You are on a ladder.", "Vous êtes sur une échelle.", "Estás en una escalera.", "Você está em uma escada.", "Jesteś na drabinie.", "Вы на лестнице.", "Merdivendesin.", "はしごにいます。", "你在梯子上。", "사다리에 올라가 있습니다.")
row("Building mode has control.", "Le mode construction contrôle le personnage.", "El modo construcción controla al personaje.", "O modo de construção controla o personagem.", "Tryb budowy przejął sterowanie.", "Управление занято режимом строительства.", "İnşa modu kontrolü devraldı.", "建築モード中です。", "建造模式正在控制角色。", "건설 모드가 조작을 제어 중입니다.")
row("Combat has control.", "Le combat contrôle le personnage.", "El combate controla al personaje.", "O combate controla o personagem.", "Walka przejęła sterowanie.", "Управление занято боем.", "Savaş kontrolü devraldı.", "戦闘の操作中です。", "战斗正在控制角色。", "전투가 조작을 제어 중입니다.")
row("Work or interaction is holding your controls.", "Une tâche ou une interaction bloque les commandes.", "Un trabajo o una interacción bloquea los controles.", "Um trabalho ou interação bloqueia os controles.", "Praca lub interakcja blokuje sterowanie.", "Работа или взаимодействие блокирует управление.", "İş veya etkileşim kontrolleri engelliyor.", "作業または操作が入力をロックしています。", "工作或互动锁定了操作。", "작업이나 상호작용이 조작을 막고 있습니다.")
row("The game has paused your controls.", "Le jeu a suspendu vos commandes.", "El juego ha suspendido tus controles.", "O jogo suspendeu seus controles.", "Gra wstrzymała sterowanie.", "Игра приостановила управление.", "Oyun kontrolleri duraklattı.", "ゲームが操作を一時停止しています。", "游戏已暂停角色操作。", "게임이 조작을 일시 중지했습니다.")
row("This job requires more mastery.", "Cette tâche demande plus de maîtrise.", "Este trabajo exige más dominio.", "Este trabalho exige mais domínio.", "Ta praca wymaga wyższej biegłości.", "Для работы нужен более высокий навык.", "Bu iş daha fazla ustalık gerektirir.", "この作業にはより高い熟練度が必要です。", "这项工作需要更高的熟练度。", "이 작업에는 더 높은 숙련도가 필요합니다.")
row("This job requires mastery {0}. You have {1}.", "Cette tâche exige la maîtrise {0}. Vous avez {1}.", "Este trabajo exige dominio {0}. Tienes {1}.", "Este trabalho exige domínio {0}. Você tem {1}.", "Ta praca wymaga biegłości {0}. Masz {1}.", "Нужен навык {0}. У вас {1}.", "Bu iş {0} ustalık gerektirir. Sende {1} var.", "必要な熟練度は{0}です。現在は{1}です。", "这项工作需要熟练度 {0}。你目前是 {1}。", "필요 숙련도는 {0}입니다. 현재 {1}입니다.")
row("Your tool has no durability left for this job.", "Votre outil est trop usé pour cette tâche.", "Tu herramienta está demasiado desgastada.", "Sua ferramenta está desgastada demais.", "Narzędzie jest zbyt zużyte.", "Инструмент слишком изношен.", "Aletin bu iş için fazla yıpranmış.", "道具の耐久度が足りません。", "工具耐久不足。", "도구의 내구도가 부족합니다.")
row("You need more insanity for this job.", "Cette tâche demande plus de folie.", "Este trabajo exige más locura.", "Este trabalho exige mais insanidade.", "Ta praca wymaga większego szaleństwa.", "Для работы нужно больше безумия.", "Bu iş daha fazla delilik gerektirir.", "この作業には狂気が足りません。", "这项工作需要更多疯狂值。", "이 작업에는 광기가 더 필요합니다.")
row("Equip the tool this job requires.", "Équipez l’outil nécessaire.", "Equipa la herramienta necesaria.", "Equipe a ferramenta necessária.", "Wyposaż się w odpowiednie narzędzie.", "Возьмите нужный инструмент.", "Gerekli aleti kuşan.", "必要な道具を装備してください。", "请装备所需工具。", "필요한 도구를 장착하세요.")
row("You need more energy for this job.", "Cette tâche demande plus d’énergie.", "Este trabajo exige más energía.", "Este trabalho exige mais energia.", "Ta praca wymaga więcej energii.", "Для работы нужно больше энергии.", "Bu iş daha fazla enerji gerektirir.", "この作業にはエネルギーが足りません。", "这项工作需要更多体力。", "이 작업에는 기력이 더 필요합니다.")
row("This job is unavailable right now.", "Cette tâche est indisponible pour le moment.", "Este trabajo no está disponible ahora.", "Este trabalho está indisponível no momento.", "Ta praca jest teraz niedostępna.", "Работа сейчас недоступна.", "Bu iş şu anda yapılamıyor.", "今はこの作業ができません。", "目前无法进行这项工作。", "지금은 이 작업을 할 수 없습니다.")
row("No work target selected. Face the object and try again.", "Aucune cible. Tournez-vous vers l’objet et réessayez.", "Sin objetivo. Mira hacia el objeto y vuelve a intentarlo.", "Sem alvo de trabalho. Vire-se para o objeto e tente de novo.", "Brak celu pracy. Obróć się w stronę obiektu i spróbuj ponownie.", "Цель не выбрана. Повернитесь к объекту и повторите.", "İş hedefi yok. Nesneye dön ve tekrar dene.", "作業対象がありません。対象に向き直して再試行してください。", "未选择工作目标。请面向物体重试。", "작업 대상이 없습니다. 물체를 바라보고 다시 시도하세요.")
row("Nothing to interact with. Move closer and face the object.", "Rien avec quoi interagir. Approchez-vous et faites face à l’objet.", "Nada con que interactuar. Acércate y mira hacia el objeto.", "Nada com que interagir. Aproxime-se e vire-se para o objeto.", "Brak obiektu interakcji. Podejdź bliżej i odwróć się do niego.", "Нет объекта для взаимодействия. Подойдите ближе и повернитесь к нему.", "Etkileşim hedefi yok. Yaklaş ve nesneye dön.", "操作対象がありません。近づいて対象を向いてください。", "附近没有可互动目标。请靠近并面向物体。", "상호작용 대상이 없습니다. 가까이 가서 물체를 바라보세요.")
row("This object has no interaction available.", "Aucune interaction disponible avec cet objet.", "Este objeto no tiene interacción disponible.", "Este objeto não tem interação disponível.", "Nie można teraz użyć tego obiektu.", "С этим объектом нельзя взаимодействовать.", "Bu nesneyle etkileşim kurulamıyor.", "この対象は操作できません。", "此物体没有可用互动。", "이 물체와 상호작용할 수 없습니다.")
row("No input lock detected.", "Aucun blocage détecté.", "No se detectó ningún bloqueo de controles.", "Nenhum bloqueio de controle detectado.", "Nie wykryto blokady sterowania.", "Блокировка управления не обнаружена.", "Giriş kilidi algılanmadı.", "操作のロックは検出されませんでした。", "未检测到操作锁定。", "조작 잠금이 감지되지 않았습니다.")
row("F9 saves diagnostics.", "F9 enregistre les diagnostics.", "F9 guarda el diagnóstico.", "F9 salva o diagnóstico.", "F9 zapisuje diagnostykę.", "F9 сохраняет диагностику.", "F9 tanı verilerini kaydeder.", "F9で診断情報を保存します。", "按 F9 保存诊断。", "F9로 진단 정보를 저장합니다.")
row("Stop resting", "Arrêter de se reposer", "Dejar de descansar", "Parar de descansar", "Przerwij odpoczynek", "Прервать отдых", "Dinlenmeyi bırak", "休憩をやめる", "结束休息", "휴식 중단")
row("Leave stuck scene", "Quitter la scène bloquée", "Salir de la escena atascada", "Sair da cena travada", "Opuść zablokowaną scenę", "Выйти из зависшей сцены", "Takılan sahneden çık", "止まったシーンから退出", "退出卡住的场景", "멈춘 장면 나가기")
row("Release work controls", "Libérer les commandes de travail", "Liberar los controles de trabajo", "Liberar controles de trabalho", "Odblokuj sterowanie pracą", "Разблокировать управление работой", "İş kontrollerini serbest bırak", "作業の操作を解除", "解除工作操作锁定", "작업 조작 잠금 해제")
row("This shop is busy. Try again when the other player finishes.", "Cette boutique est occupée. Réessaie quand l’autre joueur a terminé.", "Esta tienda está ocupada. Vuelve a intentarlo cuando termine el otro jugador.", "Esta loja está ocupada. Tente novamente quando o outro jogador terminar.", "Ten sklep jest zajęty. Spróbuj ponownie, gdy drugi gracz skończy.", "Магазин занят. Попробуйте снова, когда другой игрок закончит.", "Bu dükkân meşgul. Diğer oyuncu işini bitirince tekrar dene.", "他のプレイヤーが取引中です。取引が終わったらもう一度お試しください。", "其他玩家正在交易。请等对方结束后再试。", "다른 플레이어가 거래 중입니다. 거래가 끝나면 다시 시도하세요.")
row("Server administration", "Administration du serveur", "Administración del servidor", "Administração do servidor", "Administracja serwerem", "Управление сервером", "Sunucu yönetimi", "サーバー管理", "服务器管理", "서버 관리")
row("Remove player", "Expulser le joueur", "Expulsar jugador", "Remover jogador", "Wyrzuć gracza", "Исключить игрока", "Oyuncuyu çıkar", "プレイヤーを退出させる", "移除玩家", "플레이어 내보내기")
row("Remove {0}", "Expulser {0}", "Expulsar a {0}", "Remover {0}", "Wyrzuć {0}", "Исключить {0}", "{0} adlı oyuncuyu çıkar", "{0}を退出させる", "移除 {0}", "{0} 내보내기")
row("Players online ({0})", "Joueurs en ligne ({0})", "Jugadores conectados ({0})", "Jogadores online ({0})", "Gracze online ({0})", "Игроков в сети ({0})", "Çevrimiçi oyuncular ({0})", "オンラインのプレイヤー（{0}）", "在线玩家（{0}）", "접속 중인 플레이어({0}명)")
row("Enter the one-time pairing code from the server owner.", "Saisissez le code à usage unique fourni par le propriétaire du serveur.", "Introduce el código de un solo uso del dueño del servidor.", "Insira o código de uso único do proprietário do servidor.", "Wpisz jednorazowy kod od właściciela serwera.", "Введите одноразовый код от владельца сервера.", "Sunucu sahibinin verdiği tek kullanımlık kodu girin.", "サーバー所有者から受け取ったワンタイムコードを入力してください。", "请输入服务器所有者提供的一次性配对码。", "서버 소유자가 준 일회용 코드를 입력하세요.")
row("Pair as operator", "Devenir opérateur", "Vincular como operador", "Vincular como operador", "Uzyskaj dostęp operatora", "Получить права оператора", "Operatör olarak eşleştir", "オペレーターとして登録", "配对为管理员", "운영자로 연결")
row("Disconnect {0} from the server?", "Déconnecter {0} du serveur ?", "¿Desconectar a {0} del servidor?", "Desconectar {0} do servidor?", "Rozłączyć gracza {0} z serwerem?", "Отключить {0} от сервера?", "{0} adlı oyuncunun bağlantısı kesilsin mi?", "{0}をサーバーから切断しますか？", "要断开 {0} 与服务器的连接吗？", "{0}의 서버 연결을 끊을까요?")
row("Server operator access removed.", "Droits d’opérateur révoqués.", "Se revocó el acceso de operador.", "Acesso de operador revogado.", "Odebrano uprawnienia operatora.", "Права оператора отозваны.", "Operatör yetkisi kaldırıldı.", "オペレーター権限が取り消されました。", "管理员权限已撤销。", "운영자 권한이 해제되었습니다.")
row("Server operator access granted.", "Droits d’opérateur accordés.", "Se concedió acceso de operador.", "Acesso de operador concedido.", "Przyznano uprawnienia operatora.", "Выданы права оператора.", "Operatör yetkisi verildi.", "オペレーター権限を取得しました。", "已授予管理员权限。", "운영자 권한이 부여되었습니다.")
row("Server save queued.", "Sauvegarde du serveur en attente.", "Guardado del servidor en cola.", "Salvamento do servidor na fila.", "Zapis serwera w kolejce.", "Сохранение сервера поставлено в очередь.", "Sunucu kaydı sıraya alındı.", "サーバーの保存を予約しました。", "服务器保存已排队。", "서버 저장이 대기열에 추가되었습니다.")
row("Save and stop server", "Sauvegarder et arrêter le serveur", "Guardar y detener el servidor", "Salvar e parar o servidor", "Zapisz i zatrzymaj serwer", "Сохранить и остановить сервер", "Kaydet ve sunucuyu durdur", "保存してサーバーを停止", "保存并关闭服务器", "저장 후 서버 종료")
row("Stop server", "Arrêter le serveur", "Detener el servidor", "Parar o servidor", "Zatrzymaj serwer", "Остановить сервер", "Sunucuyu durdur", "サーバーを停止", "关闭服务器", "서버 종료")
row("Save the world and stop the server? Everyone will disconnect.", "Sauvegarder le monde et arrêter le serveur ? Tout le monde sera déconnecté.", "¿Guardar el mundo y detener el servidor? Se desconectarán todos los jugadores.", "Salvar o mundo e parar o servidor? Todos serão desconectados.", "Zapisać świat i zatrzymać serwer? Wszyscy gracze zostaną rozłączeni.", "Сохранить мир и остановить сервер? Все игроки отключатся.", "Dünya kaydedilsin ve sunucu durdurulsun mu? Herkesin bağlantısı kesilecek.", "ワールドを保存してサーバーを停止しますか？全員の接続が切断されます。", "保存世界并关闭服务器？所有玩家都将断开连接。", "세계를 저장하고 서버를 종료할까요? 모든 플레이어의 연결이 끊깁니다.")
row("Saving before shutdown…", "Sauvegarde avant l’arrêt…", "Guardando antes de detener el servidor…", "Salvando antes de parar o servidor…", "Zapisywanie przed zatrzymaniem serwera…", "Сохранение перед остановкой…", "Sunucu durdurulmadan önce kaydediliyor…", "サーバー停止前に保存しています…", "正在关服前保存…", "서버 종료 전 저장 중…")
row("Choose a saved game first.", "Choisissez d’abord une sauvegarde.", "Elige primero una partida guardada.", "Escolha primeiro um jogo salvo.", "Najpierw wybierz zapis gry.", "Сначала выберите сохранение.", "Önce kayıtlı bir oyun seçin.", "先にセーブデータを選んでください。", "请先选择存档。", "먼저 저장된 게임을 선택하세요.")
row("The server copy is incomplete.", "La copie du serveur est incomplète.", "La copia del servidor está incompleta.", "A cópia do servidor está incompleta.", "Kopia serwera jest niepełna.", "Копия для сервера неполная.", "Sunucu kopyası eksik.", "サーバー用コピーが不完全です。", "服务器存档副本不完整。", "서버 복사본이 불완전합니다.")
row("The server is already running.", "Le serveur est déjà en cours d’exécution.", "El servidor ya está en marcha.", "O servidor já está em execução.", "Serwer już działa.", "Сервер уже запущен.", "Sunucu zaten çalışıyor.", "サーバーはすでに稼働しています。", "服务器已在运行。", "서버가 이미 실행 중입니다.")
row("Enter valid save and backup settings.", "Saisissez des paramètres de sauvegarde valides.", "Introduce valores válidos de guardado y copia de seguridad.", "Insira configurações válidas de salvamento e backup.", "Podaj prawidłowe ustawienia zapisu i kopii zapasowych.", "Укажите допустимые параметры сохранения и резервного копирования.", "Geçerli kayıt ve yedekleme ayarları girin.", "有効な保存とバックアップの設定を入力してください。", "请输入有效的保存和备份设置。", "올바른 저장 및 백업 설정을 입력하세요.")
row("Enter a local IPv4 address.", "Saisissez une adresse IPv4 locale.", "Introduce una dirección IPv4 local.", "Insira um endereço IPv4 local.", "Wpisz lokalny adres IPv4.", "Введите локальный адрес IPv4.", "Yerel bir IPv4 adresi girin.", "ローカル IPv4 アドレスを入力してください。", "请输入本机 IPv4 地址。", "로컬 IPv4 주소를 입력하세요.")
row("Complete the backup restore before starting the server.", "Terminez la restauration avant de démarrer le serveur.", "Completa la restauración antes de iniciar el servidor.", "Conclua a restauração antes de iniciar o servidor.", "Dokończ przywracanie kopii przed uruchomieniem serwera.", "Завершите восстановление копии перед запуском сервера.", "Sunucuyu başlatmadan önce yedeği geri yüklemeyi tamamlayın.", "サーバーの起動前にバックアップの復元を完了してください。", "请先完成备份恢复，再启动服务器。", "서버를 시작하기 전에 백업 복원을 완료하세요.")
row("Could not start the dedicated server.", "Impossible de démarrer le serveur dédié.", "No se pudo iniciar el servidor dedicado.", "Não foi possível iniciar o servidor dedicado.", "Nie udało się uruchomić serwera dedykowanego.", "Не удалось запустить выделенный сервер.", "Özel sunucu başlatılamadı.", "専用サーバーを起動できませんでした。", "无法启动专用服务器。", "전용 서버를 시작할 수 없습니다.")
row("Wait until the server is ready.", "Attendez que le serveur soit prêt.", "Espera a que el servidor esté listo.", "Aguarde até que o servidor esteja pronto.", "Poczekaj, aż serwer będzie gotowy.", "Дождитесь готовности сервера.", "Sunucu hazır olana kadar bekleyin.", "サーバーの準備が整うまでお待ちください。", "请等待服务器就绪。", "서버가 준비될 때까지 기다리세요.")
row("Wait for the previous request to finish.", "Attendez la fin de la demande précédente.", "Espera a que termine la solicitud anterior.", "Aguarde a conclusão do pedido anterior.", "Poczekaj na zakończenie poprzedniego żądania.", "Дождитесь выполнения предыдущего запроса.", "Önceki isteğin tamamlanmasını bekleyin.", "前のリクエストが終わるまでお待ちください。", "请等待上一条请求完成。", "이전 요청이 끝날 때까지 기다리세요.")
row("Server settings", "Paramètres du serveur", "Ajustes del servidor", "Configurações do servidor", "Ustawienia serwera", "Настройки сервера", "Sunucu ayarları", "サーバー設定", "服务器设置", "서버 설정")
row("Choose saved game", "Choisir une sauvegarde", "Elegir partida guardada", "Escolher jogo salvo", "Wybierz zapis gry", "Выбрать сохранение", "Kayıtlı oyunu seç", "セーブデータを選択", "选择存档", "저장된 게임 선택")
row("Server operators", "Opérateurs du serveur", "Operadores del servidor", "Operadores do servidor", "Operatorzy serwera", "Операторы сервера", "Sunucu operatörleri", "サーバーオペレーター", "服务器管理员", "서버 운영자")
row("Dedicated server", "Serveur dédié", "Servidor dedicado", "Servidor dedicado", "Serwer dedykowany", "Выделенный сервер", "Özel sunucu", "専用サーバー", "专用服务器", "전용 서버")
row("Starting server…", "Démarrage du serveur…", "Iniciando servidor…", "Iniciando servidor…", "Uruchamianie serwera…", "Запуск сервера…", "Sunucu başlatılıyor…", "サーバーを起動しています…", "正在启动服务器…", "서버 시작 중…")
row("Server ready", "Serveur prêt", "Servidor listo", "Servidor pronto", "Serwer gotowy", "Сервер готов", "Sunucu hazır", "サーバー準備完了", "服务器已就绪", "서버 준비 완료")
row("Saving world…", "Sauvegarde du monde…", "Guardando el mundo…", "Salvando o mundo…", "Zapisywanie świata…", "Сохранение мира…", "Dünya kaydediliyor…", "ワールドを保存しています…", "正在保存世界…", "월드 저장 중…")
row("Server ready · World saved", "Serveur prêt · Monde sauvegardé", "Servidor listo · Mundo guardado", "Servidor pronto · Mundo salvo", "Serwer gotowy · Świat zapisany", "Сервер готов · Мир сохранён", "Sunucu hazır · Dünya kaydedildi", "準備完了 · ワールド保存済み", "服务器已就绪 · 世界已保存", "서버 준비 완료 · 월드 저장됨")
row("Server stopped", "Serveur arrêté", "Servidor detenido", "Servidor parado", "Serwer zatrzymany", "Сервер остановлен", "Sunucu durduruldu", "サーバー停止済み", "服务器已停止", "서버 중지됨")
row("Server failed to start", "Échec du démarrage du serveur", "No se pudo iniciar el servidor", "Falha ao iniciar o servidor", "Nie udało się uruchomić serwera", "Не удалось запустить сервер", "Sunucu başlatılamadı", "サーバーの起動に失敗しました", "服务器启动失败", "서버 시작 실패")
row("Server offline", "Serveur hors ligne", "Servidor desconectado", "Servidor offline", "Serwer offline", "Сервер не в сети", "Sunucu çevrimdışı", "サーバーはオフラインです", "服务器离线", "서버 오프라인")
row("Choose a save to create a separate server world.", "Choisissez une sauvegarde pour créer un monde serveur séparé.", "Elige una partida guardada para crear un mundo de servidor independiente.", "Escolha um jogo salvo para criar um mundo separado no servidor.", "Wybierz zapis, aby utworzyć oddzielny świat na serwerze.", "Выберите сохранение, чтобы создать отдельный мир сервера.", "Ayrı bir sunucu dünyası oluşturmak için bir kayıt seçin.", "サーバー専用ワールドを作るセーブデータを選んでください。", "选择存档以创建独立的服务器世界。", "별도의 서버 월드를 만들 저장 파일을 선택하세요.")
row("Start server", "Démarrer le serveur", "Iniciar servidor", "Iniciar servidor", "Uruchom serwer", "Запустить сервер", "Sunucuyu başlat", "サーバーを起動", "启动服务器", "서버 시작")
row("Join server", "Rejoindre le serveur", "Unirse al servidor", "Entrar no servidor", "Dołącz do serwera", "Подключиться к серверу", "Sunucuya katıl", "サーバーに参加", "加入服务器", "서버 참가")
row("Back up world", "Créer une copie de secours", "Crear copia de seguridad", "Fazer backup do mundo", "Utwórz kopię zapasową świata", "Создать резервную копию мира", "Dünyayı yedekle", "ワールドをバックアップ", "备份世界", "월드 백업")
row("Request queued.", "Demande en attente.", "Solicitud en cola.", "Solicitação na fila.", "Żądanie w kolejce.", "Запрос поставлен в очередь.", "İstek sıraya alındı.", "リクエストを受け付けました。", "请求已排队。", "요청이 대기열에 추가되었습니다.")
row("Stop the server to change startup settings.", "Arrêtez le serveur pour modifier les paramètres de démarrage.", "Detén el servidor para cambiar los ajustes de inicio.", "Pare o servidor para alterar as configurações de inicialização.", "Zatrzymaj serwer, aby zmienić ustawienia startowe.", "Остановите сервер, чтобы изменить параметры запуска.", "Başlangıç ayarlarını değiştirmek için sunucuyu durdurun.", "起動設定を変更するにはサーバーを停止してください。", "请停止服务器后再修改启动设置。", "시작 설정을 변경하려면 서버를 중지하세요.")
row("Listen address", "Adresse d’écoute", "Dirección de escucha", "Endereço de escuta", "Adres nasłuchiwania", "Адрес прослушивания", "Dinleme adresi", "待ち受けアドレス", "监听地址", "수신 주소")
row("Autosave interval (seconds)", "Intervalle de sauvegarde auto. (secondes)", "Intervalo de autoguardado (segundos)", "Intervalo de salvamento automático (segundos)", "Interwał autozapisu (sekundy)", "Интервал автосохранения (секунды)", "Otomatik kayıt aralığı (saniye)", "自動保存間隔（秒）", "自动保存间隔（秒）", "자동 저장 간격(초)")
row("Backup interval (seconds)", "Intervalle de copie de secours (secondes)", "Intervalo de copias de seguridad (segundos)", "Intervalo de backup (segundos)", "Interwał kopii zapasowych (sekundy)", "Интервал резервного копирования (секунды)", "Yedekleme aralığı (saniye)", "バックアップ間隔（秒）", "备份间隔（秒）", "백업 간격(초)")
row("Backups to keep", "Copies de secours à garder", "Copias de seguridad que se conservan", "Backups a manter", "Liczba przechowywanych kopii", "Число хранимых копий", "Saklanacak yedek sayısı", "保存するバックアップ数", "保留的备份数量", "보관할 백업 수")
row("Pause when no one is playing", "Mettre en pause sans joueur", "Pausar si no hay jugadores", "Pausar quando ninguém estiver jogando", "Wstrzymaj grę bez graczy", "Пауза при отсутствии игроков", "Kimse oynamıyorsa duraklat", "プレイヤーがいない時に一時停止", "无人游玩时暂停", "플레이어가 없을 때 일시 정지")
row("Use 0 to turn off automatic saves or backups.", "Utilisez 0 pour désactiver les sauvegardes ou copies de secours automatiques.", "Usa 0 para desactivar el guardado automático o las copias de seguridad.", "Use 0 para desativar salvamentos ou backups automáticos.", "Wpisz 0, aby wyłączyć autozapis lub automatyczne kopie.", "Введите 0, чтобы отключить автосохранение или резервное копирование.", "Otomatik kayıtları veya yedekleri kapatmak için 0 girin.", "自動保存やバックアップを無効にするには 0 を入力してください。", "设为 0 可关闭自动保存或备份。", "자동 저장이나 백업을 끄려면 0을 입력하세요.")
row("The server uses its own copy of your save.", "Le serveur utilise sa propre copie de votre sauvegarde.", "El servidor usa su propia copia de tu partida guardada.", "O servidor usa uma cópia própria do seu jogo salvo.", "Serwer korzysta z własnej kopii zapisu.", "Сервер использует отдельную копию вашего сохранения.", "Sunucu, kaydınızın kendi kopyasını kullanır.", "サーバーはセーブデータの専用コピーを使います。", "服务器使用存档的独立副本。", "서버는 별도의 저장 파일 복사본을 사용합니다.")
row("Server copy · {0}", "Copie du serveur · {0}", "Copia del servidor · {0}", "Cópia do servidor · {0}", "Kopia serwera · {0}", "Копия сервера · {0}", "Sunucu kopyası · {0}", "サーバー用コピー · {0}", "服务器副本 · {0}", "서버 복사본 · {0}")
row("Add operator", "Ajouter un opérateur", "Añadir operador", "Adicionar operador", "Dodaj operatora", "Добавить оператора", "Operatör ekle", "オペレーターを追加", "添加管理员", "운영자 추가")
row("Send the pairing code privately. It works once and expires after 10 minutes.", "Envoyez le code en privé. Il est à usage unique et expire après 10 minutes.", "Envía el código en privado. Solo sirve una vez y caduca en 10 minutos.", "Envie o código em particular. Ele vale uma vez e expira após 10 minutos.", "Przekaż kod prywatnie. Można go użyć raz przez 10 minut.", "Передайте код лично. Он действует один раз в течение 10 минут.", "Eşleştirme kodunu özelden gönderin. Tek kullanımlıktır ve 10 dakika sonra sona erer.", "登録コードは個別に送ってください。コードは1回限り有効で、10分で期限切れになります。", "请私下发送配对码。配对码只能使用一次，10 分钟后过期。", "연결 코드를 비공개로 보내세요. 한 번만 사용할 수 있으며 10분 후 만료됩니다.")
row("Copy pairing code", "Copier le code d’association", "Copiar código de vinculación", "Copiar código de vínculo", "Kopiuj kod parowania", "Копировать код подключения", "Eşleştirme kodunu kopyala", "登録コードをコピー", "复制配对码", "연결 코드 복사")
row("Pairing code copied.", "Code d’association copié.", "Código de vinculación copiado.", "Código de vínculo copiado.", "Skopiowano kod parowania.", "Код подключения скопирован.", "Eşleştirme kodu kopyalandı.", "登録コードをコピーしました。", "已复制配对码。", "연결 코드를 복사했습니다.")
row("Operator name", "Nom de l’opérateur", "Nombre del operador", "Nome do operador", "Nazwa operatora", "Имя оператора", "Operatör adı", "オペレーター名", "管理员名称", "운영자 이름")
row("Create pairing code", "Créer un code d’association", "Crear código de vinculación", "Criar código de vínculo", "Utwórz kod parowania", "Создать код подключения", "Eşleştirme kodu oluştur", "登録コードを作成", "创建配对码", "연결 코드 생성")
row("Use letters, numbers, spaces, periods, hyphens, or underscores in the operator name.", "Utilisez des lettres, chiffres, espaces, points, tirets ou tirets bas dans le nom.", "Usa letras, números, espacios, puntos, guiones o guiones bajos en el nombre.", "Use letras, números, espaços, pontos, hífens ou sublinhados no nome.", "W nazwie użyj liter, cyfr, spacji, kropek, myślników lub podkreśleń.", "Используйте в имени латинские буквы, цифры, пробелы, точки, дефисы или подчёркивания.", "Operatör adında harf, rakam, boşluk, nokta, kısa çizgi veya alt çizgi kullanın.", "名前には半角英数字、スペース、ピリオド、ハイフン、アンダースコアを使ってください。", "管理员名称可使用英文字母、数字、空格、句点、连字符或下划线。", "운영자 이름에는 영문자, 숫자, 공백, 마침표, 하이픈 또는 밑줄을 사용하세요.")
row("Revoke operator access", "Retirer les droits d’opérateur", "Revocar permisos de operador", "Revogar acesso de operador", "Odbierz dostęp operatora", "Отозвать права оператора", "Operatör yetkisini kaldır", "オペレーター権限を取り消す", "撤销管理员权限", "운영자 권한 해제")
row("Revoke operator access for {0}?", "Retirer les droits d’opérateur de {0} ?", "¿Revocar los permisos de operador de {0}?", "Revogar o acesso de operador de {0}?", "Odebrać dostęp operatora graczowi {0}?", "Отозвать права оператора у {0}?", "{0} adlı operatörün yetkisi kaldırılsın mı?", "{0} のオペレーター権限を取り消しますか？", "撤销 {0} 的管理员权限？", "{0}의 운영자 권한을 해제할까요?")
row("Changes are saved to this server copy.", "Les modifications sont enregistrées dans cette copie du serveur.", "Los cambios se guardan en esta copia del servidor.", "As alterações são salvas nesta cópia do servidor.", "Zmiany są zapisywane w tej kopii serwera.", "Изменения сохраняются в этой копии сервера.", "Değişiklikler bu sunucu kopyasına kaydedilir.", "変更はこのサーバー用コピーに保存されます。", "更改将保存到此服务器副本。", "변경 사항은 이 서버 복사본에 저장됩니다.")
row("The server declined the request.", "Le serveur a refusé la demande.", "El servidor rechazó la solicitud.", "O servidor recusou o pedido.", "Serwer odrzucił żądanie.", "Сервер отклонил запрос.", "Sunucu isteği reddetti.", "サーバーが要求を拒否しました。", "服务器拒绝了请求。", "서버가 요청을 거부했습니다.")
row("Operator access is available for this connection only.", "Les droits d’opérateur sont limités à cette connexion.", "El acceso de operador solo vale para esta conexión.", "O acesso de operador só vale para esta conexão.", "Dostęp operatora działa tylko w tym połączeniu.", "Права оператора действуют только для этого подключения.", "Operatör yetkisi yalnızca bu bağlantıda geçerli.", "オペレーター権限はこの接続中のみ有効です。", "管理员权限仅在此次连接期间有效。", "운영자 권한은 이번 접속에서만 유효합니다.")
row("Set in server config", "Réglé dans la configuration du serveur", "Definido en la configuración del servidor", "Definido na configuração do servidor", "Z konfiguracji serwera", "Задано в настройках сервера", "Sunucu ayarlarında belirlenmiş", "サーバー設定で固定", "由服务器配置指定", "서버 설정에서 지정됨")
row("Change this in server config and restart.", "Modifiez la configuration du serveur, puis redémarrez.", "Cambia esto en la configuración del servidor y reinicia.", "Altere na configuração do servidor e reinicie.", "Zmień to w konfiguracji i uruchom serwer ponownie.", "Измените настройки сервера и перезапустите его.", "Sunucu ayarından değiştirip yeniden başlatın.", "サーバー設定を変更して再起動してください。", "请修改服务器配置并重启。", "서버 설정을 변경하고 재시작하세요.")
row("Manage players", "Gérer les joueurs", "Gestionar jugadores", "Gerenciar jogadores", "Zarządzaj graczami", "Управление игроками", "Oyuncuları yönet", "プレイヤー管理", "管理玩家", "플레이어 관리")
row("Operator access active", "Accès opérateur actif", "Acceso de operador activo", "Acesso de operador ativo", "Dostęp operatora aktywny", "Права оператора активны", "Operatör yetkisi etkin", "オペレーター権限が有効です", "管理员权限已启用", "운영자 권한 활성화")
row("Pairing code", "Code d’association", "Código de vinculación", "Código de vinculação", "Kod parowania", "Код привязки", "Eşleştirme kodu", "登録コード", "配对码", "연결 코드")
row("Enter the 32-character code.", "Saisissez le code de 32 caractères.", "Introduce el código de 32 caracteres.", "Insira o código de 32 caracteres.", "Wpisz kod składający się z 32 znaków.", "Введите код из 32 символов.", "32 karakterli kodu girin.", "32文字のコードを入力してください。", "请输入 32 位配对码。", "32자 코드를 입력하세요.")
row("Waiting for the server…", "En attente du serveur…", "Esperando al servidor…", "Aguardando o servidor…", "Oczekiwanie na serwer…", "Ожидание ответа сервера…", "Sunucu bekleniyor…", "サーバーの応答を待っています…", "正在等待服务器…", "서버 응답 대기 중…")
row("Invalid or expired code. Ask the server owner for a new one.", "Code invalide ou expiré. Demandez-en un nouveau au propriétaire du serveur.", "Código inválido o caducado. Pide uno nuevo al dueño del servidor.", "Código inválido ou expirado. Peça outro ao proprietário do servidor.", "Kod jest nieprawidłowy lub wygasł. Poproś właściciela serwera o nowy.", "Код неверен или просрочен. Попросите владельца сервера выдать новый.", "Kod geçersiz veya süresi dolmuş. Sunucu sahibinden yeni bir kod isteyin.", "コードが無効か期限切れです。サーバー所有者に新しいコードを頼んでください。", "配对码无效或已过期。请向服务器所有者索取新码。", "코드가 잘못되었거나 만료되었습니다. 서버 소유자에게 새 코드를 요청하세요.")
row("The server didn’t reply. Try again.", "Le serveur n’a pas répondu. Réessayez.", "El servidor no respondió. Inténtalo de nuevo.", "O servidor não respondeu. Tente novamente.", "Serwer nie odpowiedział. Spróbuj ponownie.", "Сервер не ответил. Попробуйте снова.", "Sunucu yanıt vermedi. Tekrar deneyin.", "サーバーから応答がありません。もう一度お試しください。", "服务器未响应。请重试。", "서버가 응답하지 않았습니다. 다시 시도하세요.")
row("This player is no longer available.", "Ce joueur n’est plus disponible.", "Este jugador ya no está disponible.", "Este jogador não está mais disponível.", "Ten gracz jest już niedostępny.", "Этот игрок больше недоступен.", "Bu oyuncu artık mevcut değil.", "このプレイヤーは現在選べません。", "此玩家已不可用。", "이 플레이어를 더 이상 선택할 수 없습니다.")
row("They can rejoin the server.", "Le joueur pourra rejoindre le serveur à nouveau.", "El jugador podrá volver a unirse al servidor.", "O jogador poderá entrar no servidor novamente.", "Gracz może ponownie dołączyć do serwera.", "Игрок сможет снова подключиться к серверу.", "Oyuncu sunucuya yeniden katılabilir.", "このプレイヤーはサーバーに再参加できます。", "此玩家可以重新加入服务器。", "이 플레이어는 서버에 다시 접속할 수 있습니다.")
row("Changes apply to everyone on this server.", "Les changements s’appliquent à tous sur ce serveur.", "Los cambios se aplican a todos en este servidor.", "As mudanças se aplicam a todos neste servidor.", "Zmiany dotyczą wszystkich na tym serwerze.", "Изменения действуют для всех на сервере.", "Değişiklikler sunucudaki herkes için geçerlidir.", "変更はこのサーバーの全員に適用されます。", "更改对该服务器上的所有玩家生效。", "변경 사항은 이 서버의 모든 플레이어에게 적용됩니다.")
row("Quest turn-in increase per extra player", "Coût des remises de quête par joueur supplémentaire", "Aumento de entregas de misión por jugador adicional", "Aumento da entrega de missão por jogador extra", "Wzrost kosztu oddania zadania za dodatkowego gracza", "Рост цены сдачи заданий за каждого дополнительного игрока", "Ek oyuncu başına görev teslimi artışı", "追加プレイヤーごとのクエスト納品増加", "每多一名玩家增加的任务交付量", "추가 플레이어당 퀘스트 납품량 증가")
row("Applies to 30 quest turn-ins. One player pays for the party.", "Concerne 30 remises de quête. Un joueur paie pour le groupe.", "Afecta a 30 entregas de misión. Un jugador paga por el grupo.", "Vale para 30 entregas de missão. Um jogador paga pelo grupo.", "Dotyczy 30 zadań. Jeden gracz płaci za całą drużynę.", "Действует для 30 сдач заданий. Один игрок платит за всю группу.", "30 görev teslimi için geçerlidir. Bir oyuncu grup adına öder.", "30件の納品に適用されます。1人がパーティーの分を納品します。", "适用于 30 项任务交付。由一名玩家代表全队支付。", "퀘스트 납품 30건에 적용됩니다. 한 플레이어가 파티를 대표해 납품합니다.")
row("Another player is handing in this quest.", "Un autre joueur remet cette quête.", "Otro jugador está entregando esta misión.", "Outro jogador está entregando esta missão.", "Inny gracz właśnie oddaje to zadanie.", "Другой игрок сдаёт это задание.", "Bu görevi başka bir oyuncu teslim ediyor.", "別のプレイヤーがこのクエストを納品中です。", "另一名玩家正在交付此任务。", "다른 플레이어가 이 퀘스트를 납품 중입니다.")
row("The quest price changed. Reopen the dialogue.", "Le coût de la quête a changé. Rouvrez le dialogue.", "El coste de la misión ha cambiado. Vuelve a abrir el diálogo.", "O custo da missão mudou. Reabra o diálogo.", "Koszt zadania się zmienił. Otwórz ponownie okno rozmowy.", "Цена задания изменилась. Откройте диалог заново.", "Görev bedeli değişti. Konuşmayı yeniden aç.", "納品数が変わりました。会話を開き直してください。", "任务交付量已变化。请重新打开对话。", "퀘스트 납품량이 바뀌었습니다. 대화를 다시 여세요.")
row("Crew options", "Options d’équipe", "Opciones del grupo", "Opções do grupo", "Opcje drużyny", "Настройки группы", "Ekip seçenekleri", "仲間の設定", "团队选项", "파티 옵션")
row("Help with active work", "Aider au travail en cours", "Ayudar con el trabajo en curso", "Ajudar no trabalho em andamento", "Pomoc przy rozpoczętej pracy", "Помощь в текущей работе", "Devam eden işe yardım", "作業中の仕事を手伝う", "协助正在进行的工作", "진행 중인 작업 돕기")
row("Town orders for the crew", "Commandes de la ville en équipe", "Pedidos de la ciudad para el grupo", "Pedidos da cidade para o grupo", "Zamówienia miasta dla drużyny", "Городские заказы для группы", "Ekip için kasaba siparişleri", "仲間と街の注文を引き受ける", "团队城镇订单", "파티 마을 주문")
row("Shop stock and cash per guest", "Stock et caisse par invité", "Stock y dinero por invitado", "Estoque e caixa por convidado", "Towar i gotówka na gościa", "Товары и деньги за гостя", "Misafir başına stok ve para", "ゲストごとの在庫と所持金", "每位访客增加的库存和现金", "게스트당 상점 재고와 현금")
row("Battle difficulty by participants", "Difficulté selon les combattants", "Dificultad según los combatientes", "Dificuldade por participante", "Trudność według liczby uczestników", "Сложность по числу бойцов", "Katılımcıya göre savaş zorluğu", "参加人数に応じた戦闘難易度", "按参战人数调整战斗难度", "참가 인원에 따른 전투 난이도")
row("Extra morgue deliveries", "Livraisons supplémentaires à la morgue", "Entregas extra a la morgue", "Entregas extras ao necrotério", "Dodatkowe dostawy do kostnicy", "Дополнительные доставки в морг", "Ek morg teslimatları", "安置所への追加搬入", "额外停尸房运送", "영안실 추가 운송")
row("Meals for the crew", "Repas pour le groupe", "Comidas para el grupo", "Refeições para o grupo", "Posiłki dla drużyny", "Еда для группы", "Ekip yemekleri", "仲間の食事", "团队餐食", "파티 식사")
row("Crew", "Équipe", "Grupo", "Grupo", "Drużyna", "Группа", "Ekip", "仲間", "团队", "파티")
row("Join battle", "Rejoindre le combat", "Unirse al combate", "Entrar na batalha", "Dołącz do walki", "Вступить в бой", "Savaşa katıl", "戦闘に参加", "加入战斗", "전투 참가")
row("Stay here", "Rester ici", "Quedarse aquí", "Ficar aqui", "Zostań tutaj", "Остаться здесь", "Burada kal", "ここに残る", "留在这里", "여기에 남기")
row("An arena battle is preparing. Join from the Co-op menu.", "Un combat se prépare dans l’arène. Rejoignez-le depuis le menu Coop.", "Se prepara un combate en la arena. Únete desde el menú Cooperativo.", "Uma batalha está sendo preparada na arena. Entre pelo menu Cooperativo.", "Na arenie szykuje się walka. Dołącz w menu kooperacji.", "На арене готовится бой. Вступите через меню совместной игры.", "Arena savaşı hazırlanıyor. İş birliği menüsünden katıl.", "闘技場の戦闘準備中です。協力プレイメニューから参加できます。", "竞技场战斗正在准备。可从合作菜单加入。", "투기장 전투를 준비 중입니다. 협동 메뉴에서 참가하세요.")
row("Contribute", "Contribuer", "Aportar", "Contribuir", "Przekaż", "Внести", "Katkıda bulun", "納める", "贡献", "기여")
row("Start crew order", "Lancer la commande d’équipe", "Iniciar pedido del grupo", "Iniciar pedido do grupo", "Rozpocznij zamówienie drużyny", "Начать групповой заказ", "Ekip siparişine başla", "仲間の注文を開始", "开始团队订单", "파티 주문 시작")
row("Order complete. A new order is available tomorrow.", "Commande terminée. Une nouvelle sera disponible demain.", "Pedido completado. Mañana habrá otro.", "Pedido concluído. Outro estará disponível amanhã.", "Zamówienie wykonane. Jutro pojawi się kolejne.", "Заказ выполнен. Следующий будет доступен завтра.", "Sipariş tamamlandı. Yeni sipariş yarın açılacak.", "注文を達成しました。次の注文は明日受付開始です。", "订单已完成。明天会有新订单。", "주문을 완료했습니다. 내일 새 주문이 열립니다.")
row("Serve at home or a battle camp. Take your serving where the meal was set.", "Servez le repas chez le gardien ou dans un camp. Prenez votre portion là où le repas a été servi.", "Sirve en casa o en un campamento. Toma tu ración donde se sirvió la comida.", "Sirva em casa ou num acampamento. Pegue sua porção onde a refeição foi servida.", "Podaj posiłek w domu lub obozie. Odbierz porcję tam, gdzie podano posiłek.", "Подайте еду дома или в лагере. Получите порцию там, где накрыли стол.", "Yemeği evde veya savaş kampında servis et. Porsiyonunu yemeğin hazırlandığı yerde al.", "食事は自宅か戦闘キャンプで用意できます。用意した場所で受け取ってください。", "可在家中或战斗营地摆放餐食。请到摆放餐食的地点领取。", "집이나 전투 야영지에서 식사를 차리세요. 차린 곳에서 한 끼를 받으세요.")
row("Servings available · {0}", "Portions disponibles · {0}", "Raciones disponibles · {0}", "Porções disponíveis · {0}", "Dostępne porcje · {0}", "Доступно порций · {0}", "Mevcut porsiyon · {0}", "残りの食事 · {0}", "可领取份数 · {0}", "남은 식사 · {0}")
row("Serve bread", "Servir du pain", "Servir pan", "Servir pão", "Podaj chleb", "Подать хлеб", "Ekmek servis et", "パンを出す", "摆放面包", "빵 차리기")
row("You already had a serving today.", "Vous avez déjà pris une portion aujourd’hui.", "Ya has tomado una ración hoy.", "Você já comeu uma porção hoje.", "Dzisiaj już zjedzono twoją porcję.", "Сегодня вы уже получили порцию.", "Bugün zaten bir porsiyon aldın.", "今日はすでに食事を受け取りました。", "你今天已经领取过一份。", "오늘은 이미 한 끼를 먹었습니다.")
row("Take a serving", "Prendre une portion", "Tomar una ración", "Pegar uma porção", "Weź porcję", "Взять порцию", "Bir porsiyon al", "食事を受け取る", "领取一份", "한 끼 받기")
row("{0} · {1}/{2}", "{0} · {1}/{2}", "{0} · {1}/{2}", "{0} · {1}/{2}", "{0} · {1}/{2}", "{0} · {1}/{2}", "{0} · {1}/{2}", "{0} · {1}/{2}", "{0} · {1}/{2}", "{0} · {1}/{2}")
row("{0} ×{1}", "{0} ×{1}", "{0} ×{1}", "{0} ×{1}", "{0} ×{1}", "{0} ×{1}", "{0} ×{1}", "{0} ×{1}", "{0} ×{1}", "{0} ×{1}")
row("Crew achievement earned · {0}", "Succès d’équipe obtenu · {0}", "Logro de equipo conseguido · {0}", "Conquista do grupo obtida · {0}", "Zdobyto osiągnięcie drużyny · {0}", "Достижение группы получено · {0}", "Ekip başarımı açıldı · {0}", "仲間の実績を獲得 · {0}", "已获得团队成就 · {0}", "파티 업적 달성 · {0}")
row("Many Hands", "Toutes les mains à l’œuvre", "Muchas manos", "Muitas mãos", "Wiele rąk do pracy", "Много рук", "Çok el bir iş", "力を合わせて", "众人拾柴", "여럿이 함께")
row("Everybody Pitched In", "Tout le monde a participé", "Todos arrimaron el hombro", "Todos contribuíram", "Wszyscy się dołożyli", "Все внесли вклад", "Herkes el attı", "みんなで協力", "人人出力", "모두가 힘을 보탰다")
row("The Crew’s Table", "La table de l’équipe", "La mesa del equipo", "A mesa do grupo", "Stół drużyny", "Общий стол", "Ekibin sofrası", "仲間の食卓", "团队餐桌", "파티의 식탁")
row("Crew achievements", "Succès d’équipe", "Logros de equipo", "Conquistas do grupo", "Osiągnięcia drużyny", "Достижения группы", "Ekip başarımları", "仲間の実績", "团队成就", "파티 업적")
row("Finish one batch with another keeper.", "Terminez une production avec un autre gardien.", "Termina un lote con otro guardián.", "Conclua um lote com outro guardião.", "Ukończ partię razem z innym strażnikiem.", "Завершите одну партию вместе с другим смотрителем.", "Bir partiyi başka bir mezarlık bekçisiyle tamamla.", "別の墓守と一緒に一つの作業を完了してください。", "与另一位守墓人共同完成一批制作。", "다른 묘지기와 함께 제작 한 건을 완료하세요.")
row("Finish a crew order with two or more contributors.", "Terminez une commande d’équipe avec au moins deux participants.", "Completa un pedido de equipo con al menos dos participantes.", "Conclua um pedido do grupo com pelo menos dois participantes.", "Ukończ zamówienie drużyny z udziałem co najmniej dwóch osób.", "Выполните заказ группы с участием как минимум двух игроков.", "En az iki kişinin katkısıyla bir ekip siparişini tamamla.", "二人以上で品物を納め、仲間の注文を完了してください。", "至少两人共同提交物品并完成一份团队订单。", "두 명 이상이 물품을 기여해 파티 주문을 완료하세요.")
row("Share one crew meal with at least two keepers.", "Partagez un repas d’équipe entre au moins deux gardiens.", "Comparte una comida de equipo entre al menos dos guardianes.", "Compartilhe uma refeição do grupo entre pelo menos dois guardiões.", "Podziel posiłek drużyny między co najmniej dwóch strażników.", "Разделите одну трапезу группы между двумя или более смотрителями.", "Bir ekip yemeğini en az iki bekçi arasında paylaş.", "二人以上の墓守で仲間の食事を分け合ってください。", "至少两位守墓人共享同一顿团队餐。", "두 명 이상의 묘지기가 파티 식사를 함께 나누세요.")
row("{0} · Earned", "{0} · Obtenu", "{0} · Conseguido", "{0} · Obtida", "{0} · Zdobyte", "{0} · Получено", "{0} · Kazanıldı", "{0} · 獲得済み", "{0} · 已获得", "{0} · 달성")
row("Crew reward · +1 town happiness", "Récompense d’équipe · +1 au bonheur de la ville", "Recompensa de equipo · +1 de felicidad del pueblo", "Recompensa do grupo · +1 de felicidade da cidade", "Nagroda drużyny · +1 zadowolenia miasta", "Награда группы · +1 к счастью города", "Ekip ödülü · +1 kasaba mutluluğu", "仲間への報酬 · 町の幸福度 +1", "团队奖励 · 城镇幸福度 +1", "파티 보상 · 마을 행복도 +1")
row("The crew earned this. Join the next attempt for personal credit.", "L’équipe a obtenu ce succès. Participez à la prochaine tentative pour l’obtenir aussi.", "El equipo lo ha conseguido. Participa en el próximo intento para obtenerlo.", "O grupo obteve a conquista. Participe da próxima tentativa para obtê-la também.", "Drużyna zdobyła osiągnięcie. Dołącz do następnej próby, aby zdobyć je osobiście.", "Группа получила достижение. Примите участие в следующей попытке, чтобы получить его лично.", "Ekip bu başarımı kazandı. Kendin kazanmak için sonraki denemeye katıl.", "仲間が獲得済みです。次に参加すると自分の実績になります。", "团队已达成。参与下一次挑战即可获得个人成就。", "파티가 달성했습니다. 다음 시도에 참여해 개인 업적을 받으세요.")
row("Achievement gameplay rewards", "Récompenses de jeu des succès", "Recompensas de juego por logros", "Recompensas de jogo por conquistas", "Nagrody w grze za osiągnięcia", "Игровые награды за достижения", "Başarım oyun ödülleri", "実績のゲーム内報酬", "成就游戏奖励", "업적 게임 보상")
row("Production milestones", "Paliers de production", "Hitos de producción", "Marcos de produção", "Progi produkcji", "Этапы производства", "Üretim aşamaları", "生産マイルストーン", "生产里程碑", "생산 이정표")
row("Track production milestones", "Suivre les paliers de production", "Registrar hitos de producción", "Registrar marcos de produção", "Śledź progi produkcji", "Отслеживать этапы производства", "Üretim aşamalarını izle", "生産マイルストーンを記録", "追踪生产里程碑", "생산 이정표 추적")
row("Production speed bonuses", "Bonus de vitesse de production", "Bonificaciones de velocidad de producción", "Bônus de velocidade de produção", "Premie do szybkości produkcji", "Бонусы скорости производства", "Üretim hızı bonusları", "生産速度ボーナス", "生产速度加成", "생산 속도 보너스")
row("Include zombie workers", "Inclure les travailleurs zombies", "Incluir trabajadores zombis", "Incluir trabalhadores zumbis", "Uwzględnij pracujące zombie", "Учитывать зомби-работников", "Zombi işçileri dahil et", "ゾンビ作業員も対象にする", "包含僵尸工人", "좀비 일꾼 포함")
row("Bonus at {0} units", "Bonus à {0} unités", "Bonificación a las {0} unidades", "Bônus com {0} unidades", "Premia przy {0} jednostkach", "Бонус за {0} единиц", "{0} birimde bonus", "{0} 個でのボーナス", "达到 {0} 单位的加成", "{0}개 달성 보너스")
row("Sand dug", "Sable extrait", "Arena extraída", "Areia extraída", "Wydobyty piasek", "Добыто песка", "Kazılan kum", "掘った砂", "挖出的沙子", "채굴한 모래")
row("Clay dug", "Argile extraite", "Arcilla extraída", "Argila extraída", "Wydobyta glina", "Добыто глины", "Kazılan kil", "掘った粘土", "挖出的黏土", "채굴한 점토")
row("Boards made", "Planches fabriquées", "Tablas fabricadas", "Tábuas produzidas", "Wykonane deski", "Изготовлено досок", "Üretilen tahtalar", "作った板材", "制作的木板", "제작한 판자")
row("Logging", "Coupe de bois", "Tala", "Corte de madeira", "Wyrąb drewna", "Лесозаготовка", "Odunculuk", "伐採", "伐木", "벌목")
row("Mining", "Extraction minière", "Minería", "Mineração", "Górnictwo", "Горное дело", "Madencilik", "採掘", "采矿", "채광")
row("Foraging", "Cueillette", "Recolección", "Coleta", "Zbieractwo", "Собирательство", "Toplayıcılık", "採集", "采集", "채집")
row("Crops grown", "Cultures arrivées à maturité", "Cultivos maduros", "Cultivos maduros", "Dojrzałe uprawy", "Выращено культур", "Yetiştirilen mahsuller", "育てた作物", "种植成熟的作物", "재배한 작물")
row("Workshop output", "Production de l’atelier", "Producción del taller", "Produção da oficina", "Wyroby warsztatowe", "Продукция мастерской", "Atölye üretimi", "作業場の生産量", "工坊产出", "작업장 생산량")
row("{0} · {1} total", "{0} · {1} au total", "{0} · {1} en total", "{0} · {1} no total", "{0} · łącznie {1}", "{0} · всего {1}", "{0} · toplam {1}", "{0} · 合計 {1}", "{0} · 共 {1}", "{0} · 총 {1}")
row("{0} · +{1}% speed", "{0} · vitesse +{1} %", "{0} · +{1}% de velocidad", "{0} · +{1}% de velocidade", "{0} · szybkość +{1}%", "{0} · скорость +{1}%", "{0} · hız +%{1}", "{0} · 速度 +{1}%", "{0} · 速度 +{1}%", "{0} · 속도 +{1}%")
row("Rewards add 1 town happiness for each new crew achievement.", "Chaque nouveau succès d’équipe ajoute 1 au bonheur de la ville.", "Cada logro nuevo de equipo suma 1 de felicidad al pueblo.", "Cada nova conquista do grupo adiciona 1 de felicidade à cidade.", "Każde nowe osiągnięcie drużyny daje 1 punkt zadowolenia miasta.", "Каждое новое достижение группы даёт 1 очко счастья города.", "Her yeni ekip başarımı kasaba mutluluğunu 1 artırır.", "仲間の新しい実績ごとに町の幸福度が 1 上がります。", "每个首次达成的团队成就增加 1 点城镇幸福度。", "새 파티 업적마다 마을 행복도가 1 증가합니다.")
row("Give items", "Donner des objets", "Dar objetos", "Dar itens", "Daj przedmioty", "Выдать предметы", "Eşya ver", "アイテムを渡す", "发放物品", "아이템 지급")
row("Grant zombie points", "Attribuer des points au zombie", "Dar puntos al zombi", "Dar pontos ao zumbi", "Przyznaj punkty zombie", "Начислить очки зомби", "Zombiye puan ver", "ゾンビにポイントを付与", "发放僵尸点数", "좀비 점수 지급")
row("Zombie points granted.", "Points attribués au zombie.", "Puntos concedidos al zombi.", "Pontos concedidos ao zumbi.", "Przyznano punkty zombie.", "Зомби получил очки.", "Zombiye puan verildi.", "ゾンビにポイントを付与しました。", "已发放僵尸点数。", "좀비에게 점수를 지급했습니다.")
row("Could not grant zombie points.", "Impossible d’attribuer les points au zombie.", "No se pudieron dar puntos al zombi.", "Não foi possível dar pontos ao zumbi.", "Nie udało się przyznać punktów zombie.", "Не удалось начислить очки зомби.", "Zombiye puan verilemedi.", "ゾンビにポイントを付与できませんでした。", "无法发放僵尸点数。", "좀비에게 점수를 지급할 수 없습니다.")
row("This zombie is no longer available.", "Ce zombie n’est plus disponible.", "Este zombi ya no está disponible.", "Este zumbi não está mais disponível.", "Ten zombie nie jest już dostępny.", "Этот зомби больше недоступен.", "Bu zombi artık kullanılamıyor.", "このゾンビは利用できなくなりました。", "该僵尸已不可用。", "이 좀비는 더 이상 선택할 수 없습니다.")
row("Choose a zombie", "Choisir un zombie", "Elegir un zombi", "Escolher um zumbi", "Wybierz zombie", "Выбрать зомби", "Bir zombi seç", "ゾンビを選択", "选择僵尸", "좀비 선택")
row("Find a zombie", "Rechercher un zombie", "Buscar un zombi", "Buscar um zumbi", "Znajdź zombie", "Найти зомби", "Zombi ara", "ゾンビを検索", "查找僵尸", "좀비 찾기")
row("No matching zombies.", "Aucun zombie correspondant.", "No se encontraron zombis.", "Nenhum zumbi encontrado.", "Nie znaleziono pasujących zombie.", "Подходящих зомби нет.", "Eşleşen zombi yok.", "一致するゾンビがいません。", "没有匹配的僵尸。", "일치하는 좀비가 없습니다.")
row("Red points", "Points rouges", "Puntos rojos", "Pontos vermelhos", "Czerwone punkty", "Красные очки", "Kırmızı puan", "赤ポイント", "红色点数", "빨간 점수")
row("Green points", "Points verts", "Puntos verdes", "Pontos verdes", "Zielone punkty", "Зелёные очки", "Yeşil puan", "緑ポイント", "绿色点数", "초록 점수")
row("Blue points", "Points bleus", "Puntos azules", "Pontos azuis", "Niebieskie punkty", "Синие очки", "Mavi puan", "青ポイント", "蓝色点数", "파란 점수")
row("Choose a player", "Choisir un joueur", "Elegir jugador", "Escolher jogador", "Wybierz gracza", "Выберите игрока", "Oyuncu seç", "プレイヤーを選ぶ", "选择玩家", "플레이어 선택")
row("Change player", "Changer de joueur", "Cambiar jugador", "Trocar jogador", "Zmień gracza", "Сменить игрока", "Oyuncuyu değiştir", "プレイヤーを変更", "更换玩家", "플레이어 변경")
row("Change item", "Changer d’objet", "Cambiar objeto", "Trocar item", "Zmień przedmiot", "Сменить предмет", "Eşyayı değiştir", "アイテムを変更", "更换物品", "아이템 변경")
row("No star", "Sans étoile", "Sin estrella", "Sem estrela", "Bez gwiazdki", "Без звезды", "Yıldızsız", "星なし", "无星", "별 없음")
row("Bronze star", "Étoile de bronze", "Estrella de bronce", "Estrela de bronze", "Brązowa gwiazdka", "Бронзовая звезда", "Bronz yıldız", "銅の星", "铜星", "동별")
row("Silver star", "Étoile d’argent", "Estrella de plata", "Estrela de prata", "Srebrna gwiazdka", "Серебряная звезда", "Gümüş yıldız", "銀の星", "银星", "은별")
row("Gold star", "Étoile d’or", "Estrella de oro", "Estrela de ouro", "Złota gwiazdka", "Золотая звезда", "Altın yıldız", "金の星", "金星", "금별")
row("Quality {0}", "Qualité {0}", "Calidad {0}", "Qualidade {0}", "Jakość {0}", "Качество {0}", "Kalite {0}", "品質 {0}", "品质 {0}", "품질 {0}")
row("{0} red / {1} white", "{0} rouges / {1} blancs", "{0} rojas / {1} blancas", "{0} vermelhos / {1} brancos", "{0} czerwonych / {1} białych", "{0} красных / {1} белых", "{0} kırmızı / {1} beyaz", "赤 {0} / 白 {1}", "红 {0} / 白 {1}", "빨강 {0} / 하양 {1}")
row("Quantity", "Quantité", "Cantidad", "Quantidade", "Liczba", "Количество", "Miktar", "個数", "数量", "수량")
row("Waiting for the player’s inventory…", "Vérification de l’inventaire du joueur…", "Esperando el inventario del jugador…", "Aguardando o inventário do jogador…", "Oczekiwanie na ekwipunek gracza…", "Ожидание инвентаря игрока…", "Oyuncunun envanteri bekleniyor…", "プレイヤーの持ち物を確認中…", "正在等待玩家的物品栏…", "플레이어 인벤토리를 확인하는 중…")
row("Delivery is unconfirmed. Check with the player before sending again.", "Remise non confirmée. Vérifiez auprès du joueur avant de renvoyer.", "Entrega sin confirmar. Consulta al jugador antes de volver a enviar.", "Entrega não confirmada. Consulte o jogador antes de reenviar.", "Dostawa niepotwierdzona. Zapytaj gracza przed ponowną wysyłką.", "Доставка не подтверждена. Уточните у игрока перед повторной отправкой.", "Teslimat doğrulanmadı. Tekrar göndermeden önce oyuncuya sor.", "配布を確認できません。再送信する前にプレイヤーに確認してください。", "尚未确认发放。再次发送前请向玩家确认。", "지급 여부를 확인하지 못했습니다. 다시 보내기 전에 플레이어에게 확인하세요.")
row("Place nearby", "Déposer à proximité", "Dejar cerca", "Colocar por perto", "Połóż w pobliżu", "Положить рядом", "Yakına bırak", "近くに置く", "放在附近", "근처에 놓기")
row("Items placed beside the player.", "Objets déposés à côté du joueur.", "Objetos dejados junto al jugador.", "Itens colocados ao lado do jogador.", "Przedmioty położono obok gracza.", "Предметы положены рядом с игроком.", "Eşyalar oyuncunun yanına bırakıldı.", "プレイヤーのそばにアイテムを置きました。", "物品已放在玩家身旁。", "플레이어 곁에 아이템을 놓았습니다.")
row("Only some items were placed beside the player.", "Seule une partie des objets a été déposée à côté du joueur.", "Solo se dejaron algunos objetos junto al jugador.", "Apenas alguns itens foram colocados ao lado do jogador.", "Tylko część przedmiotów położono obok gracza.", "Рядом с игроком положена только часть предметов.", "Oyuncunun yanına yalnızca bazı eşyalar bırakıldı.", "一部のアイテムだけをプレイヤーのそばに置きました。", "部分物品已放在玩家身旁。", "일부 아이템만 플레이어 곁에 놓았습니다.")
row("Could not place items beside the player.", "Impossible de déposer les objets à côté du joueur.", "No se pudieron dejar los objetos junto al jugador.", "Não foi possível colocar os itens ao lado do jogador.", "Nie udało się położyć przedmiotów obok gracza.", "Не удалось положить предметы рядом с игроком.", "Eşyalar oyuncunun yanına bırakılamadı.", "プレイヤーのそばにアイテムを置けませんでした。", "无法将物品放在玩家身旁。", "플레이어 곁에 아이템을 놓을 수 없습니다.")
row("Items delivered to the player’s backpack.", "Objets remis dans le sac du joueur.", "Objetos entregados en la mochila del jugador.", "Itens entregues na mochila do jogador.", "Przedmioty trafiły do plecaka gracza.", "Предметы доставлены в рюкзак игрока.", "Eşyalar oyuncunun çantasına kondu.", "プレイヤーのバックパックにアイテムを渡しました。", "物品已发放到玩家的背包。", "플레이어의 가방에 아이템을 지급했습니다.")
row("The player’s backpack does not have enough room.", "Le sac du joueur manque de place.", "No hay suficiente espacio en la mochila del jugador.", "Não há espaço suficiente na mochila do jogador.", "W plecaku gracza brakuje miejsca.", "В рюкзаке игрока недостаточно места.", "Oyuncunun çantasında yeterli yer yok.", "プレイヤーのバックパックに空きが足りません。", "玩家的背包空间不足。", "플레이어의 가방에 공간이 부족합니다.")
row("Only some items fit. Check the player’s backpack.", "Seule une partie des objets a été remise. Vérifiez le sac du joueur.", "Solo cabían algunos objetos. Revisa la mochila del jugador.", "Só alguns itens couberam. Confira a mochila do jogador.", "Zmieszczono tylko część przedmiotów. Sprawdź plecak gracza.", "В рюкзак поместилась только часть предметов. Проверьте рюкзак игрока.", "Eşyaların yalnızca bir kısmı sığdı. Oyuncunun çantasını kontrol et.", "一部だけ入りました。プレイヤーのバックパックを確認してください。", "仅部分物品放入背包。请检查玩家的背包。", "일부 아이템만 들어갔습니다. 플레이어의 가방을 확인하세요.")
row("The items were saved for the player’s next join.", "Les objets ont été enregistrés pour la prochaine connexion du joueur.", "Los objetos se guardaron para la próxima conexión del jugador.", "Os itens foram salvos para a próxima conexão do jogador.", "Przedmioty zapisano na następne połączenie gracza.", "Предметы сохранены до следующего входа игрока.", "Eşyalar oyuncunun bir sonraki katılımı için kaydedildi.", "次回の参加時に受け取れるようにアイテムを保存しました。", "物品已保存，将在玩家下次加入时发放。", "플레이어가 다음에 접속할 때 받을 수 있도록 아이템을 저장했습니다.")
row("The player already has the Inquisitor’s Medallion.", "Le joueur possède déjà le médaillon de l’inquisiteur.", "El jugador ya tiene el medallón del inquisidor.", "O jogador já tem o Medalhão do Inquisidor.", "Gracz ma już medalion inkwizytora.", "У игрока уже есть медальон инквизитора.", "Oyuncuda Engizisyoncunun Madalyonu zaten var.", "プレイヤーはすでに異端審問官のメダリオンを持っています。", "该玩家已经拥有审判官的勋章。", "플레이어가 이미 심문관의 메달을 가지고 있습니다.")
row("Could not give items. Check that the player is connected and ready.", "Impossible de donner les objets. Vérifiez que le joueur est connecté et prêt.", "No se pudieron dar los objetos. Comprueba que el jugador esté conectado y listo.", "Não foi possível dar os itens. Confira se o jogador está conectado e pronto.", "Nie udało się przekazać przedmiotów. Sprawdź, czy gracz jest połączony i gotowy.", "Выдать предметы не удалось. Убедитесь, что игрок подключён и готов.", "Eşyalar verilemedi. Oyuncunun bağlı ve hazır olduğunu kontrol et.", "アイテムを渡せませんでした。プレイヤーが接続済みで準備ができているか確認してください。", "无法发放物品。请确认玩家已连接并准备就绪。", "아이템을 지급할 수 없습니다. 플레이어가 접속해 준비되었는지 확인하세요.")
row("An operator gave you {0} × {1}.", "Un opérateur vous a donné {0} × {1}.", "Un operador te ha dado {0} × {1}.", "Um operador deu a você {0} × {1}.", "Operator dał ci {0} × {1}.", "Оператор выдал вам {0} × {1}.", "Bir operatör sana {0} × {1} verdi.", "管理者から {0} × {1} を受け取りました。", "管理员给了你 {0} × {1}。", "운영자가 {0} × {1}을 지급했습니다.")
row("The host gave you {0} × {1}.", "L’hôte vous a donné {0} × {1}.", "El anfitrión te ha dado {0} × {1}.", "O anfitrião deu a você {0} × {1}.", "Gospodarz dał ci {0} × {1}.", "Хост выдал вам {0} × {1}.", "Ev sahibi sana {0} × {1} verdi.", "ホストから {0} × {1} を受け取りました。", "主机玩家给了你 {0} × {1}。", "호스트가 {0} × {1}을 지급했습니다.")
row("Story recovery", "Récupération de l’histoire", "Recuperar la historia", "Recuperação da história", "Odzyskiwanie fabuły", "Восстановление сюжета", "Hikâyeyi kurtar", "ストーリーの復旧", "剧情恢复", "이야기 복구")
row("Recover town gate", "Réparer la porte de la ville", "Reparar la puerta de la ciudad", "Recuperar o portão da cidade", "Napraw bramę miasta", "Восстановить городские ворота", "Kasaba kapısını kurtar", "町の門を復旧", "恢复城镇大门", "마을 성문 복구")
row("Continue server dialogue", "Poursuivre le dialogue du serveur", "Continuar el diálogo del servidor", "Continuar o diálogo do servidor", "Kontynuuj dialog serwera", "Продолжить диалог сервера", "Sunucu diyaloğunu sürdür", "サーバーの会話を進める", "继续服务器对话", "서버 대화 계속")
row("Regroup at scene end", "Se regrouper à la fin de la scène", "Reagrupar al final de la escena", "Reagrupar no fim da cena", "Zbierz grupę na końcu sceny", "Собрать группу в конце сцены", "Sahne sonunda toplan", "シーンの終了地点に集合", "在场景结束地点集合", "장면 종료 지점에 모이기")
row("Advance town gate quest", "Faire avancer la quête de la porte", "Avanzar la misión de la puerta", "Avançar a missão do portão", "Przyspiesz zadanie przy bramie", "Продвинуть задание у ворот", "Kapı görevini ilerlet", "町の門のクエストを進める", "推进城门任务", "성문 퀘스트 진행")
row("Advance the town gate quest to the crossroads after the first battle? This changes the shared story.", "Faire avancer la quête de la porte jusqu’au carrefour après le premier combat ? Cela modifie l’histoire partagée.", "¿Avanzar la misión de la puerta hasta el cruce después del primer combate? Esto cambia la historia compartida.", "Avançar a missão do portão até a encruzilhada após a primeira batalha? Isso altera a história compartilhada.", "Przyspieszyć zadanie przy bramie do rozdroża po pierwszej bitwie? Zmieni to wspólną fabułę.", "Продвинуть задание у ворот до перекрёстка после первой битвы? Это изменит общий сюжет.", "İlk savaştan sonra kapı görevi kavşağa kadar ilerletilsin mi? Bu işlem ortak hikâyeyi değiştirir.", "最初の戦闘後の町の門のクエストを交差点まで進めますか？共有ストーリーが変わります。", "是否将首场战斗后的城门任务推进到十字路口？这会改变共享剧情。", "첫 전투가 끝난 뒤 성문 퀘스트를 교차로까지 진행할까요? 공동 이야기가 변경됩니다.")
row("The server did not answer. Check the world before trying again.", "Le serveur n’a pas répondu. Vérifiez l’état du monde avant de réessayer.", "El servidor no respondió. Comprueba el estado del mundo antes de volver a intentarlo.", "O servidor não respondeu. Verifique o estado do mundo antes de tentar de novo.", "Serwer nie odpowiedział. Sprawdź stan świata przed ponowną próbą.", "Сервер не ответил. Проверьте состояние мира перед повторной попыткой.", "Sunucu yanıt vermedi. Tekrar denemeden önce dünyayı kontrol et.", "サーバーから応答がありませんでした。再試行する前にワールドを確認してください。", "服务器没有响应。请先检查世界状态再试。", "서버가 응답하지 않았습니다. 다시 시도하기 전에 월드를 확인하세요.")
row("The server advanced the dialogue.", "Le serveur a fait avancer le dialogue.", "El servidor ha avanzado el diálogo.", "O servidor avançou o diálogo.", "Serwer przesunął dialog naprzód.", "Сервер продвинул диалог.", "Sunucu diyaloğu ilerletti.", "サーバーの会話を進めました。", "服务器已推进对话。", "서버 대화가 진행되었습니다.")
row("A player must make the dialogue choice or pay the cost.", "Un joueur doit choisir une réponse ou payer le coût.", "Un jugador debe elegir una respuesta o pagar el coste.", "Um jogador precisa escolher uma resposta ou pagar o custo.", "Gracz musi wybrać odpowiedź lub ponieść koszt.", "Игрок должен выбрать ответ или оплатить его стоимость.", "Bir oyuncunun diyalog seçimini yapması veya bedeli ödemesi gerekiyor.", "プレイヤーが選択肢を選ぶか、費用を支払う必要があります。", "需要一名玩家做出对话选择或支付费用。", "플레이어가 대화 선택지를 고르거나 비용을 지불해야 합니다.")
row("There is no server dialogue ready to continue.", "Aucun dialogue du serveur ne peut être poursuivi actuellement.", "No hay un diálogo del servidor listo para continuar.", "Nenhum diálogo do servidor está pronto para continuar.", "Żaden dialog serwera nie jest gotowy do kontynuacji.", "На сервере нет диалога, который можно продолжить.", "Sunucuda sürdürülebilecek diyalog yok.", "サーバーで進められる会話はありません。", "服务器目前没有可继续的对话。", "서버에서 계속할 수 있는 대화가 없습니다.")
row("Gate quest advanced. Finish the crossroads scene before regrouping.", "La quête de la porte a avancé. Terminez la scène du carrefour avant de vous regrouper.", "La misión de la puerta ha avanzado. Termina la escena del cruce antes de reagruparos.", "A missão do portão avançou. Termine a cena da encruzilhada antes de reagrupar.", "Zadanie przy bramie ruszyło dalej. Zakończ scenę na rozdrożu przed zebraniem grupy.", "Задание у ворот продвинулось. Завершите сцену на перекрёстке перед сбором группы.", "Kapı görevi ilerledi. Toplanmadan önce kavşak sahnesini bitir.", "町の門のクエストが進みました。集合する前に交差点のシーンを終えてください。", "城门任务已推进。请先完成十字路口的场景再集合。", "성문 퀘스트가 진행되었습니다. 모이기 전에 교차로 장면을 완료하세요.")
row("Gate recovery is available only after the first battle and before the gate quest is complete.", "La réparation est disponible après le premier combat et avant la fin de la quête de la porte.", "La recuperación solo está disponible después del primer combate y antes de terminar la misión de la puerta.", "A recuperação só está disponível após a primeira batalha e antes da conclusão da missão do portão.", "Odzyskiwanie jest dostępne po pierwszej bitwie i przed ukończeniem zadania przy bramie.", "Восстановление доступно после первой битвы и до завершения задания у ворот.", "Bu işlem yalnızca ilk savaştan sonra ve kapı görevi tamamlanmadan önce kullanılabilir.", "復旧できるのは最初の戦闘後から町の門のクエスト完了前までです。", "仅可在首场战斗结束后、城门任务完成前恢复。", "복구는 첫 전투 이후부터 성문 퀘스트를 완료하기 전까지만 가능합니다.")
row("Regroup sent. Busy players will travel when they are free.", "Regroupement demandé. Les joueurs occupés voyageront dès qu’ils seront libres.", "Reagrupación solicitada. Los jugadores ocupados viajarán cuando estén libres.", "Reagrupamento solicitado. Os jogadores ocupados viajarão quando estiverem livres.", "Wysłano wezwanie do grupy. Zajęci gracze dołączą, gdy będą wolni.", "Запрос на сбор отправлен. Занятые игроки переместятся, когда освободятся.", "Toplanma isteği gönderildi. Meşgul oyuncular boşaldığında gelecek.", "集合を要請しました。操作中のプレイヤーは手が空いてから移動します。", "已发出集合请求。忙碌的玩家会在空闲时传送。", "집결 요청을 보냈습니다. 진행 중인 일이 끝나면 해당 플레이어가 이동합니다.")
row("Finish the current scene first. A completed scene must provide a destination.", "Terminez d’abord la scène en cours. Une scène terminée doit fournir une destination.", "Termina primero la escena actual. Hace falta un destino de una escena terminada.", "Termine a cena atual primeiro. Uma cena concluída deve fornecer o destino.", "Najpierw zakończ obecną scenę. Potrzebny jest cel z zakończonej sceny.", "Сначала завершите текущую сцену. Нужна точка назначения из завершённой сцены.", "Önce mevcut sahneyi bitir. Hedefi tamamlanmış bir sahne belirler.", "現在のシーンを先に終えてください。移動先には完了したシーンが必要です。", "请先完成当前场景。集合地点来自已完成的场景。", "현재 장면을 먼저 완료하세요. 완료된 장면이 있어야 목적지를 정할 수 있습니다.")
row("Story recovery permission is required.", "L’autorisation de récupération de l’histoire est requise.", "Se necesita permiso para recuperar la historia.", "É preciso ter permissão de recuperação da história.", "Wymagane jest uprawnienie do odzyskiwania fabuły.", "Требуется право на восстановление сюжета.", "Hikâyeyi kurtarma izni gerekiyor.", "ストーリーの復旧権限が必要です。", "需要剧情恢复权限。", "이야기 복구 권한이 필요합니다.")
row("Regroup expired while you were busy.", "La demande de regroupement a expiré pendant que vous étiez occupé.", "La solicitud de reagrupación caducó mientras estabas ocupado.", "O pedido de reagrupamento expirou enquanto você estava ocupado.", "Wezwanie do grupy wygasło, gdy gracz był zajęty.", "Запрос на сбор истёк, пока вы были заняты.", "Meşgulken toplanma isteğinin süresi doldu.", "操作中に集合の要請が期限切れになりました。", "你忙碌期间，集合请求已过期。", "다른 일을 하는 동안 집결 요청이 만료되었습니다.")
row("Regrouping at the end of the scene.", "Regroupement à la fin de la scène.", "Reagrupando al final de la escena.", "Reagrupando no fim da cena.", "Grupa zbiera się na końcu sceny.", "Группа собирается в конце сцены.", "Sahne sonunda toplanılıyor.", "シーンの終了地点に集合します。", "正在前往场景结束地点集合。", "장면 종료 지점으로 이동합니다.")
row("You’ll regroup when your current scene, fight or rest ends.", "Vous rejoindrez le groupe après votre scène, votre combat ou votre repos.", "Te reagruparás al terminar tu escena, combate o descanso actual.", "Você volta ao grupo quando sua cena, batalha ou descanso atual terminar.", "Dołączysz do grupy po zakończeniu obecnej sceny, walki lub odpoczynku.", "Вы присоединитесь к группе после текущей сцены, боя или отдыха.", "Mevcut sahnen, savaşın veya dinlenmen bitince gruba katılacaksın.", "現在のシーン、戦闘、または休息が終わると集合します。", "当前场景、战斗或休息结束后，你会前往集合。", "현재 장면, 전투 또는 휴식이 끝나면 모입니다.")
row("Quest step advanced. You can regroup after its scene ends.", "La quête a avancé. Vous pourrez vous regrouper après la scène.", "El objetivo ha avanzado. Podréis reagruparos al terminar la escena.", "A etapa da missão avançou. O grupo pode se reunir após a cena.", "Etap zadania ruszył dalej. Możesz zebrać grupę po zakończeniu sceny.", "Этап задания продвинулся. После сцены можно собрать группу.", "Görev adımı ilerledi. Sahne bitince toplanabilirsiniz.", "クエストが進みました。シーン終了後に集合できます。", "任务步骤已推进。场景结束后即可集合。", "퀘스트가 진행되었습니다. 장면이 끝나면 모일 수 있습니다.")
row("This quest step has already changed.", "Cette étape de quête a déjà changé.", "Este objetivo ya ha cambiado.", "Esta etapa da missão já mudou.", "Ten etap zadania już się zmienił.", "Этот этап задания уже изменился.", "Bu görev adımı zaten değişti.", "このクエストの進行状況はすでに変わっています。", "该任务步骤已发生变化。", "이 퀘스트 단계는 이미 변경되었습니다.")
row("Finish the original objective, choice or payment in the game.", "Terminez l’objectif, faites le choix ou payez le coût dans le jeu.", "Completa el objetivo, elige la respuesta o haz el pago en el juego.", "Cumpra o objetivo, faça a escolha ou pague o custo no jogo.", "Wykonaj cel, dokonaj wyboru lub zapłać w grze.", "Выполните цель, сделайте выбор или оплатите стоимость в игре.", "Oyunda hedefi tamamla, seçimi yap veya bedeli öde.", "ゲーム内で目標を達成するか、選択や支払いを済ませてください。", "请在游戏中完成原目标、做出选择或支付费用。", "게임에서 목표를 완료하거나 선택 또는 지불을 마치세요.")
row("Place the body on the tutorial autopsy table and have a player stand nearby.", "Placez le corps sur la table d’autopsie du tutoriel et faites venir un joueur à côté.", "Coloca el cuerpo en la mesa de autopsias del tutorial y haz que un jugador se acerque.", "Coloque o corpo na mesa de autópsia do tutorial e deixe um jogador por perto.", "Połóż ciało na stole sekcyjnym samouczka. Gracz musi stanąć w pobliżu.", "Положите тело на стол для вскрытия из обучения. Один игрок должен быть рядом.", "Cesedi eğitimdeki otopsi masasına koy ve bir oyuncu masanın yanında dursun.", "チュートリアルの解剖台に遺体を置き、プレイヤーを近くに待機させてください。", "把尸体放在教程的解剖台上，并让一名玩家站在旁边。", "시신을 튜토리얼 부검대에 놓고 플레이어 한 명이 근처에 서게 하세요.")
row("Place the body on the tutorial autopsy table and stand nearby.", "Placez le corps sur la table d’autopsie du tutoriel et tenez-vous à côté.", "Coloca el cuerpo en la mesa de autopsias del tutorial y quédate cerca.", "Coloque o corpo na mesa de autópsia do tutorial e fique por perto.", "Połóż ciało na stole sekcyjnym samouczka i stań w pobliżu.", "Положите тело на стол для вскрытия из обучения и встаньте рядом.", "Cesedi eğitimdeki otopsi masasına koy ve masanın yanında dur.", "チュートリアルの解剖台に遺体を置き、そのそばに立ってください。", "把尸体放在教程的解剖台上，然后站在旁边。", "시신을 튜토리얼 부검대에 놓고 그 근처에 서세요.")
row("Quest recovery is busy. Let the current scene or travel finish and try again.", "La récupération est occupée. Attendez la fin de la scène ou du déplacement, puis réessayez.", "La recuperación está ocupada. Espera a que termine la escena o el viaje y vuelve a intentarlo.", "A recuperação está ocupada. Aguarde a cena ou a viagem terminar e tente de novo.", "Odzyskiwanie jest zajęte. Poczekaj na koniec sceny lub podróży i spróbuj ponownie.", "Восстановление занято. Дождитесь окончания сцены или перемещения и попробуйте снова.", "Görev kurtarma meşgul. Sahne veya yolculuk bitince tekrar dene.", "復旧は処理中です。現在のシーンや移動が終わってから再試行してください。", "任务恢复正忙。等当前场景或传送结束后重试。", "퀘스트 복구 처리 중입니다. 장면이나 이동이 끝나면 다시 시도하세요.")
row("Advance quest step", "Faire avancer la quête", "Avanzar objetivo", "Avançar etapa da missão", "Przyspiesz etap zadania", "Продвинуть этап задания", "Görev adımını ilerlet", "クエストを進める", "推进任务步骤", "퀘스트 단계 진행")
row("Advance this step in the shared world?", "Faire avancer cette étape dans le monde partagé ?", "¿Avanzar este objetivo en el mundo compartido?", "Avançar esta etapa no mundo compartilhado?", "Przyspieszyć ten etap we wspólnym świecie?", "Продвинуть этот этап в общем мире?", "Bu adım ortak dünyada ilerletilsin mi?", "共有ワールドでこのステップを進めますか？", "要推进共享世界中的这一步吗？", "공동 월드에서 이 단계를 진행할까요?")
row("Choose a quest", "Choisir une quête", "Elegir misión", "Escolher uma missão", "Wybierz zadanie", "Выбрать задание", "Görev seç", "クエストを選択", "选择任务", "퀘스트 선택")
row("Find an active quest", "Rechercher une quête active", "Buscar misión activa", "Buscar uma missão ativa", "Znajdź aktywne zadanie", "Найти активное задание", "Etkin görev bul", "進行中のクエストを検索", "查找进行中的任务", "진행 중인 퀘스트 찾기")
row("No matching quests.", "Aucune quête correspondante.", "No hay misiones que coincidan.", "Nenhuma missão encontrada.", "Brak pasujących zadań.", "Подходящих заданий нет.", "Eşleşen görev yok.", "一致するクエストがありません。", "没有匹配的任务。", "일치하는 퀘스트가 없습니다.")
row("Search Pockets", "Fouiller les poches", "Revisar bolsillos", "Revistar os bolsos", "Przeszukaj kieszenie", "Обыскать карманы", "Cepleri ara", "ポケットを探る", "搜查口袋", "주머니 수색")
row("Autopsy Tutorial", "Tutoriel d’autopsie", "Tutorial de autopsia", "Tutorial de autópsia", "Samouczek sekcji zwłok", "Обучение вскрытию", "Otopsi eğitimi", "解剖チュートリアル", "解剖教程", "부검 튜토리얼")
row("Story leader · {0}", "Responsable de l’histoire · {0}", "Líder de la historia · {0}", "Líder da história · {0}", "Prowadzący fabułę · {0}", "Ведущий сюжета · {0}", "Hikâye lideri · {0}", "ストーリー進行役 · {0}", "剧情领队 · {0}", "이야기 진행자 · {0}")
row("Make {0} story leader", "Confier l’histoire à {0}", "Hacer a {0} líder de la historia", "Tornar {0} líder da história", "Przekaż prowadzenie fabuły graczowi {0}", "Передать сюжет игроку {0}", "{0} hikâyeyi yönetsin", "{0}をストーリー進行役にする", "让 {0} 担任剧情领队", "{0} 님에게 이야기 진행 맡기기")
row("Story leader updated.", "La personne qui mène l’histoire a changé.", "Se ha cambiado al líder de la historia.", "O líder da história foi alterado.", "Zmieniono prowadzącego fabułę.", "Ведущий сюжета изменён.", "Hikâye lideri değiştirildi.", "ストーリー進行役を変更しました。", "剧情领队已更换。", "이야기 진행자를 변경했습니다.")
row("Could not change the story leader. Finish the current scene or battle first.", "Impossible de changer la personne qui mène l’histoire. Terminez d’abord la scène ou le combat.", "No se pudo cambiar al líder. Termina primero la escena o batalla actual.", "Não foi possível trocar o líder. Termine a cena ou a batalha atual.", "Nie udało się zmienić prowadzącego fabułę. Najpierw zakończ scenę lub bitwę.", "Не удалось сменить ведущего сюжета. Сначала завершите сцену или битву.", "Hikâye lideri değiştirilemedi. Önce mevcut sahneyi veya savaşı bitir.", "進行役を変更できませんでした。現在のシーンか戦闘を終えてください。", "无法更换剧情领队。请先结束当前的场景或战斗。", "진행자를 변경하지 못했습니다. 현재 장면이나 전투를 먼저 끝내세요.")
row("Follow {0} when the scene ends.", "Rejoignez {0} à la fin de la scène.", "Sigue a {0} cuando termine la escena.", "Siga {0} ao fim da cena.", "Dołącz do gracza {0} po zakończeniu sceny.", "Присоединиться к игроку {0} после сцены.", "Sahne bitince {0} adlı oyuncuya katıl.", "シーン終了時に{0}に合流します。", "场景结束时与 {0} 会合。", "장면이 끝나면 {0} 님과 합류합니다.")
row("Following after the scene.", "Vous rejoindrez le groupe à la fin de la scène.", "Te unirás al final de la escena.", "Você se juntará ao grupo após a cena.", "Dołączysz po zakończeniu sceny.", "Вы присоединитесь после сцены.", "Sahne bitince katılacaksın.", "シーン終了後に合流します。", "将在场景结束后会合。", "장면이 끝나면 합류합니다.")

row("Quest markers", "Marqueurs de quête", "Marcadores de misión", "Marcadores de missão", "Znaczniki zadań", "Метки заданий", "Görev işaretleri", "クエストマーカー", "任务标记", "퀘스트 표시")
row("Check quest markers", "Vérifier les marqueurs", "Revisar marcadores", "Verificar marcadores", "Sprawdź znaczniki", "Проверить метки", "Görev işaretlerini denetle", "クエストマーカーを確認", "检查任务标记", "퀘스트 표시 확인")
row("Hide magnifying glasses tied to completed quests for everyone. Active and unrecognized markers stay visible.", "Masque les loupes des quêtes terminées pour tout le monde. Les marqueurs actifs ou inconnus restent visibles.", "Oculta para todos las lupas de misiones completadas. Los marcadores activos y desconocidos siguen visibles.", "Oculta para todos as lupas de missões concluídas. Marcadores ativos e desconhecidos continuam visíveis.", "Ukrywa u wszystkich lupy ukończonych zadań. Aktywne i nieznane znaczniki pozostają widoczne.", "Скрывает лупы завершённых заданий у всех. Активные и неизвестные метки остаются видимыми.", "Tamamlanan görevlerin büyüteçlerini herkes için gizler. Etkin ve tanınmayan işaretler görünür kalır.", "完了したクエストの虫眼鏡を全員の画面で非表示にします。進行中と不明のマーカーは表示されます。", "为所有人隐藏已完成任务的放大镜。进行中或无法识别的标记保持可见。", "모든 플레이어에게 완료한 퀘스트의 돋보기를 숨깁니다. 진행 중이거나 알 수 없는 표시는 남습니다.")
row("The marker check is unavailable. It requires quest syncing.", "La vérification nécessite la synchronisation des quêtes.", "La revisión requiere sincronizar las misiones.", "A verificação exige sincronizar as missões.", "Sprawdzenie wymaga synchronizacji zadań.", "Для проверки нужна синхронизация заданий.", "Denetim için görev eşitlemesi gerekir.", "確認するにはクエスト同期が必要です。", "检查需要启用任务同步。", "확인하려면 퀘스트 동기화가 필요합니다.")
row("The server could not check markers.", "Le serveur n’a pas pu vérifier les marqueurs.", "El servidor no pudo revisar los marcadores.", "O servidor não pôde verificar os marcadores.", "Serwer nie mógł sprawdzić znaczników.", "Сервер не смог проверить метки.", "Sunucu işaretleri denetleyemedi.", "サーバーがマーカーを確認できませんでした。", "服务器无法检查标记。", "서버에서 표시를 확인할 수 없습니다.")
row("In your world copy · Hidden {0} · Kept {1}", "Dans votre copie du monde · Masqués {0} · Conservés {1}", "En tu copia del mundo · Ocultos {0} · Conservados {1}", "Na sua cópia do mundo · Ocultos {0} · Mantidos {1}", "W twojej kopii świata · Ukryte {0} · Zachowane {1}", "В вашей копии мира · Скрыто {0} · Сохранено {1}", "Dünya kopyanda · Gizlenen {0} · Korunan {1}", "自分のワールド · 非表示 {0} · 維持 {1}", "你的世界副本 · 隐藏 {0} · 保留 {1}", "내 월드 · 숨김 {0} · 유지 {1}")
row("Marker check sent to everyone.", "Vérification envoyée à tout le monde.", "Se envió la revisión a todos.", "Verificação enviada a todos.", "Wysłano sprawdzenie do wszystkich.", "Запрос проверки отправлен всем.", "İşaret denetimi herkese gönderildi.", "マーカーの確認を全員に送信しました。", "已向所有人发送标记检查。", "모든 플레이어에게 표시 확인을 보냈습니다.")

row("Contributions", "Contributions", "Contribuciones", "Contribuições", "Wkład", "Вклад", "Katkılar", "貢献記録", "贡献", "기여 기록")
row("Session", "Session", "Sesión", "Sessão", "Sesja", "Сеанс", "Oturum", "セッション", "本次会话", "이번 세션")
row("All time", "Depuis le début", "Historial", "Histórico", "Łącznie", "За всё время", "Tüm zamanlar", "累計", "累计", "누적")
row("Zombies", "Zombies", "Zombis", "Zumbis", "Zombie", "Зомби", "Zombiler", "ゾンビ", "僵尸", "좀비")
row("Shared production", "Production commune", "Producción compartida", "Produção compartilhada", "Wspólna produkcja", "Общее производство", "Ortak üretim", "共同生産", "共享生产", "공동 생산")
row("Crew total", "Total de l’équipe", "Total del equipo", "Total da equipe", "Razem w drużynie", "Итого по команде", "Ekip toplamı", "チーム合計", "队伍总计", "팀 합계")
row("{0} · {1} batches · {2} assists", "{0} · Lots {1} · Aides {2}", "{0} · Lotes {1} · Ayudas {2}", "{0} · Lotes {1} · Ajudas {2}", "{0} · Partie {1} · Asysty {2}", "{0} · Партии {1} · Помощь {2}", "{0} · Parti {1} · Yardım {2}", "{0} · 製作 {1} · 手伝い {2}", "{0} · 批次 {1} · 协助 {2}", "{0} · 제작 {1} · 도움 {2}")
row("Craft batches", "Lots fabriqués", "Lotes fabricados", "Lotes produzidos", "Ukończone partie", "Изготовлено партий", "Üretim partileri", "製作バッチ", "制作批次", "제작 횟수")
row("Assists", "Aides", "Ayudas", "Ajudas", "Asysty", "Случаи помощи", "Yardımlar", "手伝い", "协助次数", "도움 횟수")
row("Trees chopped", "Arbres abattus", "Árboles talados", "Árvores cortadas", "Ścięte drzewa", "Срублено деревьев", "Kesilen ağaçlar", "伐採した木", "砍伐树木", "벤 나무")
row("Logs produced", "Bûches produites", "Troncos obtenidos", "Toras produzidas", "Pozyskane kłody", "Заготовлено брёвен", "Üretilen kütükler", "集めた丸太", "产出原木", "생산한 통나무")
row("Other wood products", "Autres produits du bois", "Otros productos de madera", "Outros produtos de madeira", "Inne wyroby z drewna", "Прочие изделия из дерева", "Diğer ahşap ürünler", "その他の木製品", "其他木制品", "기타 목제품")
row("Stone quarried", "Pierre extraite", "Piedra extraída", "Pedra extraída", "Wydobyty kamień", "Добыто камня", "Çıkarılan taş", "採掘した石", "开采石料", "채굴한 돌")
row("Ore mined", "Minerai extrait", "Mineral extraído", "Minério extraído", "Wydobyta ruda", "Добыто руды", "Çıkarılan cevher", "採掘した鉱石", "开采矿石", "채굴한 광석")
row("Stone products", "Produits en pierre", "Productos de piedra", "Produtos de pedra", "Wyroby z kamienia", "Изделия из камня", "Taş ürünler", "石製品", "石制品", "석제품")
row("Ingots made", "Lingots produits", "Lingotes fabricados", "Lingotes produzidos", "Wytopione sztabki", "Выплавлено слитков", "Üretilen külçeler", "作ったインゴット", "熔炼金属锭", "제작한 주괴")
row("Metal products", "Produits métalliques", "Productos metálicos", "Produtos de metal", "Wyroby z metalu", "Изделия из металла", "Metal ürünler", "金属製品", "金属制品", "금속 제품")
row("Crops planted", "Cultures plantées", "Cultivos plantados", "Cultivos plantados", "Posadzone uprawy", "Посажено культур", "Ekilen ürünler", "植えた作物", "种植作物", "심은 작물")
row("Beds fertilized", "Parcelles fertilisées", "Bancales abonados", "Canteiros adubados", "Nawożone grządki", "Удобрено грядок", "Gübrelenen yataklar", "肥料を使った畑", "施肥地块", "비료를 준 밭")
row("Crops harvested", "Cultures récoltées", "Cultivos cosechados", "Cultivos colhidos", "Zebrane uprawy", "Собрано культур", "Hasat edilen ürünler", "収穫した作物", "收获作物", "수확한 작물")
row("Fish caught", "Poissons pêchés", "Peces capturados", "Peixes pescados", "Złowione ryby", "Поймано рыб", "Tutulan balıklar", "釣った魚", "捕获鱼类", "낚은 물고기")
row("Items foraged", "Objets ramassés", "Objetos recolectados", "Itens coletados", "Zebrane przedmioty", "Собрано ресурсов", "Toplanan eşyalar", "採取した品", "采集物品", "채집한 아이템")
row("Meals cooked", "Repas cuisinés", "Comidas cocinadas", "Refeições preparadas", "Ugotowane posiłki", "Приготовлено блюд", "Pişirilen yemekler", "作った料理", "烹饪食物", "요리한 음식")
row("Buildings placed", "Bâtiments placés", "Construcciones colocadas", "Construções colocadas", "Postawione budynki", "Размещено построек", "Yerleştirilen yapılar", "設置した建物", "放置建筑", "배치한 건물")
row("Crew order items donated", "Objets donnés aux commandes", "Artículos donados a pedidos", "Itens doados a encomendas", "Dary na zamówienia drużyny", "Внесено в заказы команды", "Ekip siparişlerine bağışlar", "チーム注文への寄付", "捐赠给队伍订单的物品", "팀 주문에 기부한 물품")
row("Other crafted items", "Autres objets fabriqués", "Otros objetos fabricados", "Outros itens produzidos", "Inne wytworzone przedmioty", "Прочие изготовленные предметы", "Diğer üretilen eşyalar", "その他の製作品", "其他制作物品", "기타 제작 아이템")
row("No contributions recorded yet.", "Aucune contribution enregistrée.", "Todavía no hay contribuciones registradas.", "Nenhuma contribuição registrada.", "Nie zapisano jeszcze żadnego wkładu.", "Вклад пока не зарегистрирован.", "Henüz katkı kaydedilmedi.", "貢献記録はまだありません。", "尚无贡献记录。", "아직 기록된 기여가 없습니다.")
row("Cutscenes", "Cinématiques", "Cinemáticas", "Cenas", "Przerywniki", "Сюжетные сцены", "Ara sahneler", "カットシーン", "过场动画", "컷신")
row("These settings apply only to you.", "Ces réglages ne concernent que vous.", "Estos ajustes solo se aplican a ti.", "Estas opções se aplicam só a você.", "Te ustawienia dotyczą tylko ciebie.", "Эти настройки действуют только для вас.", "Bu ayarlar yalnızca seni etkiler.", "この設定は自分だけに適用されます。", "这些设置仅对你生效。", "이 설정은 나에게만 적용됩니다.")
row("Never teleport for cutscenes", "Jamais de téléportation pour les cinématiques", "No teletransportarme para ver escenas", "Nunca teleportar para cenas", "Bez teleportacji do przerywników", "Без телепортации к сценам", "Ara sahnelere ışınlanma", "シーンのために移動しない", "过场动画不传送", "컷신으로 순간이동 안 함")
row("Nearby scenes can play where you are.", "Les scènes proches peuvent se jouer sur place.", "Puedes ver las escenas cercanas desde donde estás.", "Cenas próximas podem ser vistas no local.", "Pobliskie sceny mogą odtworzyć się na miejscu.", "Сцены рядом можно смотреть на месте.", "Yakındaki sahneleri bulunduğun yerden izleyebilirsin.", "近くのシーンはその場で再生できます。", "可留在原地观看附近的过场动画。", "가까운 컷신은 제자리에서 볼 수 있습니다.")
row("Watch at my own pace", "Regarder à mon rythme", "Ver a mi ritmo", "Assistir no meu ritmo", "Oglądaj we własnym tempie", "Смотреть в своём темпе", "Kendi hızımda izle", "自分のペースで見る", "按自己的节奏观看", "내 속도로 보기")
row("Advance dialogue yourself. Story choices are shared.", "Faites avancer le dialogue vous-même. Les choix sont partagés.", "Avanza el diálogo. Las decisiones de la historia son compartidas.", "Avance o diálogo. As escolhas da história são compartilhadas.", "Samodzielnie przewijaj dialogi. Decyzje są wspólne.", "Продвигайте диалог сами. Сюжетные решения общие.", "Diyaloğu kendin ilerlet. Hikâye kararları ortaktır.", "会話を自分で進めます。物語の選択は共有されます。", "自行推进对话。剧情选择由队伍共享。", "대화를 직접 넘깁니다. 이야기 선택은 공유됩니다.")
row("Ask before cutscene travel", "Demander avant de téléporter", "Preguntar antes de viajar a una escena", "Perguntar antes de teleportar para cenas", "Pytaj przed teleportacją do sceny", "Спрашивать перед телепортацией к сцене", "Sahneye ışınlanmadan önce sor", "シーンへの移動前に確認する", "传送到过场动画前询问", "컷신으로 이동하기 전에 확인")
row("Stay if the timer runs out", "Rester si le temps expire", "Quedarme si se acaba el tiempo", "Ficar no lugar se o tempo acabar", "Zostań, gdy upłynie czas", "Оставаться на месте по истечении времени", "Süre dolarsa yerinde kal", "時間切れならその場に残る", "倒计时结束后留在原地", "시간이 끝나면 제자리 유지")
row("Regroup after cutscenes", "Se regrouper après les cinématiques", "Reagruparme tras las escenas", "Reagrupar após as cenas", "Dołącz do drużyny po scenie", "Собираться вместе после сцен", "Sahnelerden sonra buluş", "シーンの後に合流する", "过场动画结束后集合", "컷신 뒤에 합류")
row("Watching at your own pace", "Lecture à votre rythme", "Viendo a tu ritmo", "Assistindo no seu ritmo", "Oglądasz we własnym tempie", "Просмотр в своём темпе", "Kendi hızında izliyorsun", "自分のペースで再生中", "正在按自己的节奏观看", "내 속도로 보는 중")
row("{0} · {1}", "{0} · {1}", "{0} · {1}", "{0} · {1}", "{0} · {1}", "{0} · {1}", "{0} · {1}", "{0} · {1}", "{0} · {1}", "{0} · {1}")
row("Work hold off", "Travail continu désactivé", "Trabajo continuo desactivado", "Trabalho contínuo desativado", "Ciągła praca wyłączona", "Непрерывная работа отключена", "Sürekli çalışma kapalı", "作業の長押しを解除", "已停止连续工作", "연속 작업 끔")
row("Work hold on · {0} to stop", "Travail continu activé · {0} pour arrêter", "Trabajo continuo activado · {0} para parar", "Trabalho contínuo ativado · {0} para parar", "Ciągła praca włączona · {0}, aby przerwać", "Непрерывная работа включена · {0} для остановки", "Sürekli çalışma açık · Durdurmak için {0}", "作業の長押し中 · {0} で解除", "连续工作中 · 按 {0} 停止", "연속 작업 중 · {0} 키로 중지")
