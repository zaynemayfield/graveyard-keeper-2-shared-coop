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

row("Choose one connection method, then press Host.",
    "Choisissez un mode de connexion, puis appuyez sur Héberger.", "Elige un método de conexión y pulsa Crear partida.", "Escolha um método de conexão e pressione Hospedar.", "Wybierz sposób połączenia, a potem naciśnij Hostuj.", "Выберите способ подключения и нажмите «Создать».", "Bir bağlantı yöntemi seçin, ardından Ev sahipliği yap'a basın.", "接続方法を選び、「ホスト」を押してください。", "选择一种连接方式，然后点击主持。", "연결 방식을 선택한 다음 호스트를 누르세요.")
row("Listens on both your home network and Tailscale.",
    "Écoute sur votre réseau local et sur Tailscale.", "Escucha en tu red local y en Tailscale.", "Aceita conexões pela rede local e pelo Tailscale.", "Nasłuchuje w sieci domowej i Tailscale.", "Принимает подключения из домашней сети и Tailscale.", "Hem ev ağınızı hem de Tailscale'i dinler.", "ホームネットワークとTailscaleの両方で接続を受け付けます。", "同时监听家庭网络和 Tailscale。", "홈 네트워크와 Tailscale 모두에서 연결을 수신합니다.")
row("Enter a port from 1 to 65535.",
    "Entrez un port entre 1 et 65535.", "Introduce un puerto entre 1 y 65535.", "Insira uma porta de 1 a 65535.", "Wpisz port od 1 do 65535.", "Введите порт от 1 до 65535.", "1 ile 65535 arasında bir port girin.", "1から65535のポートを入力してください。", "请输入 1 到 65535 之间的端口。", "1에서 65535 사이의 포트를 입력하세요.")
row("Could not start hosting: {0}",
    "Impossible d'héberger : {0}", "No se pudo crear la partida: {0}", "Não foi possível hospedar: {0}", "Nie udało się uruchomić hosta: {0}", "Не удалось создать игру: {0}", "Ev sahipliği başlatılamadı: {0}", "ホストを開始できませんでした：{0}", "无法开始主持：{0}", "호스팅을 시작하지 못했습니다: {0}")
row("Hosting is configured. Load a world to start.",
    "L'hébergement est configuré. Chargez un monde pour commencer.", "La partida está configurada. Carga un mundo para empezar.", "Hospedagem configurada. Carregue um mundo para começar.", "Host skonfigurowany. Wczytaj świat, aby rozpocząć.", "Хост настроен. Загрузите мир, чтобы начать.", "Ev sahipliği ayarlandı. Başlamak için bir dünya yükleyin.", "ホストの設定が完了しました。ワールドをロードすると開始します。", "主持已配置。加载世界以开始。", "호스팅이 설정되었습니다. 월드를 불러오면 시작됩니다.")
row("Close this window, then choose Continue, Load or New Game.",
    "Fermez cette fenêtre, puis choisissez Continuer, Charger ou Nouvelle partie.", "Cierra esta ventana y elige Continuar, Cargar o Nueva partida.", "Feche esta janela e escolha Continuar, Carregar ou Novo jogo.", "Zamknij to okno i wybierz Kontynuuj, Wczytaj lub Nowa gra.", "Закройте окно и выберите «Продолжить», «Загрузить» или «Новая игра».", "Bu pencereyi kapatıp Devam, Yükle veya Yeni oyun'u seçin.", "この画面を閉じ、「続ける」「ロード」「ニューゲーム」を選んでください。", "关闭此窗口，然后选择继续、加载或新游戏。", "이 창을 닫고 계속, 불러오기 또는 새 게임을 선택하세요.")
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
row("Players",
    "Joueurs", "Jugadores", "Jogadores", "Gracze", "Игроки", "Oyuncular", "人数", "玩家", "인원")
row("Host on Steam",
    "Héberger sur Steam", "Crear en Steam", "Hospedar na Steam", "Załóż przez Steam", "Создать через Steam", "Steam'de kur",
    "Steamでホスト", "通过 Steam 创建", "Steam으로 호스트")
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
row("Host without Steam",
    "Héberger sans Steam", "Crear sin Steam", "Hospedar sem a Steam", "Załóż bez Steam", "Создать без Steam", "Steam olmadan kur",
    "Steamを使わずにホスト", "不通过 Steam 创建", "Steam 없이 호스트")
row("Others connect to this PC. That works on the same network, over a VPN such as Tailscale, or over the internet if your router forwards the port.",
    "Les autres se connectent à ce PC. Ça marche sur le même réseau, via un VPN comme Tailscale, ou par Internet si ta box redirige le port.",
    "Los demás se conectan a este PC. Funciona en la misma red, con una VPN como Tailscale o por internet si tu router redirige el puerto.",
    "Os outros se conectam a este PC. Funciona na mesma rede, por uma VPN como o Tailscale ou pela internet se o seu roteador redirecionar a porta.",
    "Pozostali łączą się z tym komputerem. Działa to w tej samej sieci, przez VPN taki jak Tailscale albo przez internet, jeśli router przekierowuje port.",
    "Остальные подключаются к этому ПК. Это работает в одной сети, через VPN вроде Tailscale или через интернет, если роутер перенаправляет порт.",
    "Diğerleri bu bilgisayara bağlanır. Aynı ağda, Tailscale gibi bir VPN ile ya da modemin portu yönlendiriyorsa internet üzerinden çalışır.",
    "ほかの人がこのPCに接続します。同じネットワーク内、TailscaleなどのVPN経由、またはルーターでポートを転送していればインターネット経由で使えます。",
    "其他人会连接到这台电脑。在同一网络中、通过 Tailscale 这类 VPN，或者在路由器转发了端口时通过互联网都可以。",
    "다른 사람들이 이 PC에 접속합니다. 같은 네트워크, Tailscale 같은 VPN, 또는 공유기에서 포트를 포워딩했다면 인터넷으로도 됩니다.")
row("Show my addresses",
    "Afficher mes adresses", "Mostrar mis direcciones", "Mostrar meus endereços", "Pokaż moje adresy", "Показать мои адреса", "Adreslerimi göster",
    "自分のアドレスを表示", "显示我的地址", "내 주소 보기")
row("Hide my addresses",
    "Masquer mes adresses", "Ocultar mis direcciones", "Ocultar meus endereços", "Ukryj moje adresy", "Скрыть мои адреса", "Adreslerimi gizle",
    "自分のアドレスを隠す", "隐藏我的地址", "내 주소 숨기기")
row("Copy",
    "Copier", "Copiar", "Copiar", "Kopiuj", "Копировать", "Kopyala", "コピー", "复制", "복사")
row("Address copied.",
    "Adresse copiée.", "Dirección copiada.", "Endereço copiado.", "Adres skopiowany.", "Адрес скопирован.", "Adres kopyalandı.",
    "アドレスをコピーしました。", "地址已复制。", "주소를 복사했습니다.")
row("Host",
    "Héberger", "Crear", "Hospedar", "Załóż", "Создать", "Kur", "ホスト", "创建", "호스트")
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
row("Join by address",
    "Rejoindre par adresse", "Unirse por dirección", "Entrar pelo endereço", "Dołącz przez adres", "Присоединиться по адресу", "Adresle katıl",
    "アドレスで参加", "通过地址加入", "주소로 참가")
row("Address",
    "Adresse", "Dirección", "Endereço", "Adres", "Адрес", "Adres", "アドレス", "地址", "주소")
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
row("Join without copying",
    "Rejoindre sans copier", "Unirse sin copiar", "Entrar sem copiar", "Dołącz bez kopiowania", "Присоединиться без копирования", "Kopyalamadan katıl",
    "コピーせずに参加", "不复制直接加入", "복사 없이 참가")
row("Only when you both have the same save.",
    "Seulement si vous avez tous les deux la même sauvegarde.", "Solo si los dos tenéis la misma partida guardada.",
    "Só quando vocês dois têm o mesmo save.", "Tylko gdy oboje macie ten sam zapis.", "Только если у вас обоих одно и то же сохранение.",
    "Sadece ikiniz de aynı kayda sahipseniz.", "2人が同じセーブデータを持っている場合のみ。", "仅当你们有相同的存档时。", "둘 다 같은 저장 파일이 있을 때만.")
row("Done. Load the same save as the host to join {0}.",
    "C'est prêt. Charge la même sauvegarde que l'hôte pour rejoindre {0}.",
    "Listo. Carga la misma partida que el anfitrión para unirte a {0}.",
    "Pronto. Carregue o mesmo save do anfitrião para entrar em {0}.",
    "Gotowe. Wczytaj ten sam zapis co gospodarz, aby dołączyć do {0}.",
    "Готово. Загрузи то же сохранение, что и хост, чтобы присоединиться к {0}.",
    "Hazır. {0} adresine katılmak için kurucuyla aynı kaydı yükle.",
    "準備完了。{0}に参加するには、ホストと同じセーブデータをロードしてください。",
    "准备好了。载入和房主相同的存档即可加入 {0}。",
    "준비됐습니다. {0}에 참가하려면 호스트와 같은 저장 파일을 불러오세요.")
row("Watch {0}'s scene",
    "Regarder la scène de {0}", "Ver la escena de {0}", "Assistir à cena de {0}", "Obejrzyj scenę: {0}", "Смотреть сцену: {0}", "{0} adlı oyuncunun sahnesini izle", "{0}のシーンを見る", "观看 {0} 的剧情", "{0} 님의 장면 보기")
row("Quick message",
    "Message rapide", "Mensaje rápido", "Mensagem rápida", "Szybka wiadomość", "Быстрое сообщение", "Hızlı mesaj", "クイックメッセージ", "快捷消息", "빠른 메시지")
row("Come here!", "Viens ici !", "¡Ven aquí!", "Vem aqui!", "Chodź tutaj!", "Иди сюда!", "Buraya gel!", "こっちに来て！", "过来！", "이리 와!")
row("Look at this!", "Regarde ça !", "¡Mira esto!", "Olha isso!", "Spójrz na to!", "Посмотри!", "Şuna bak!", "これを見て！", "看这个！", "이것 좀 봐!")
row("Wait for me!", "Attends-moi !", "¡Espérame!", "Me espera!", "Zaczekaj na mnie!", "Подожди меня!", "Beni bekle!", "待って！", "等等我！", "기다려 줘!")
row("Thanks!", "Merci !", "¡Gracias!", "Obrigado!", "Dzięki!", "Спасибо!", "Teşekkürler!", "ありがとう！", "谢谢！", "고마워!")
row("Yes.", "Oui.", "Sí.", "Sim.", "Tak.", "Да.", "Evet.", "はい。", "好的。", "응.")
row("No.", "Non.", "No.", "Não.", "Nie.", "Нет.", "Hayır.", "いいえ。", "不。", "아니.")
row("I'm going to sleep.", "Je vais dormir.", "Me voy a dormir.", "Vou dormir.", "Idę spać.", "Я иду спать.", "Uyumaya gidiyorum.", "寝るね。", "我去睡觉了。", "자러 갈게.")
row("Write a message",
    "Écrire un message", "Escribir un mensaje", "Escrever uma mensagem", "Napisz wiadomość", "Написать сообщение", "Mesaj yaz", "メッセージを書く", "发送消息", "메시지 쓰기")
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
row("Everyone sleeps",
    "Tout le monde dort", "Todos duermen", "Todos dormem", "Wszyscy śpią", "Спят все", "Herkes uyuyunca",
    "全員が眠る", "所有人都睡着", "모두 잠들 때")
row("I sleep",
    "Je dors", "Yo duermo", "Eu durmo", "Ja śpię", "Сплю я", "Ben uyuyunca",
    "自分が眠る", "我睡着", "내가 잘 때")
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
row("World saved. Use Continue to resume from this save.", "Monde sauvegardé. Choisissez Continuer pour reprendre cette sauvegarde.", "Mundo guardado. Usa Continuar para reanudar desde este guardado.", "Mundo salvo. Use Continuar para retomar deste ponto.", "Świat zapisany. Wybierz Kontynuuj, aby wrócić do tego zapisu.", "Мир сохранён. Выбери «Продолжить», чтобы загрузить это сохранение.", "Dünya kaydedildi. Bu kayıttan dönmek için Devam Et’i seç.", "ワールドを保存しました。「続ける」でこのセーブから再開できます。", "世界已保存。选择“继续”即可从此存档恢复。", "월드를 저장했습니다. 계속하기를 선택하면 이 저장 지점에서 재개합니다.")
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
row("The host sleeps", "L’hôte dort", "Duerme el anfitrión", "O anfitrião dorme", "Host śpi", "Ведущий спит", "Sunucu uyur", "ホストが寝る", "主机玩家睡觉", "호스트가 잠듦")
row("On", "Activé", "Activado", "Ativado", "Wł.", "Вкл.", "Açık", "オン", "开启", "켜짐")
row("Off", "Désactivé", "Desactivado", "Desativado", "Wył.", "Выкл.", "Kapalı", "オフ", "关闭", "꺼짐")
row("Guest teleport to party members", "Téléportation des invités vers le groupe", "Invitados se teletransportan al grupo", "Convidados podem ir ao grupo", "Teleportacja gości do drużyny", "Телепортация гостей к группе", "Misafirler gruba ışınlanabilir", "ゲストが仲間にテレポート", "允许访客传送到队友", "게스트의 파티원 순간이동")
row("Shared money and tech points", "Argent et points techniques communs", "Dinero y puntos de tecnología compartidos", "Dinheiro e pontos de tecnologia compartilhados", "Wspólne pieniądze i punkty techniki", "Общие деньги и тех. очки", "Ortak para ve teknoloji puanları", "お金と技術ポイントを共有", "共享金钱和科技点", "돈과 기술 점수 공유")
row("Economy changes take effect the next time you host this world.", "L’économie change à la prochaine session de ce monde.", "La economía cambia cuando vuelvas a alojar este mundo.", "A economia muda ao hospedar este mundo novamente.", "Ekonomia zmieni się przy następnym hostowaniu tego świata.", "Экономика изменится при следующем запуске этого мира.", "Ekonomi ayarları bu dünyayı tekrar açınca uygulanır.", "経済設定は次にこのワールドをホストするときに反映されます。", "经济设置会在下次主持此世界时生效。", "경제 변경은 이 월드를 다시 호스트할 때 적용됩니다.")
row("Default", "Par défaut", "Predeterminado", "Padrão", "Domyślne", "По умолчанию", "Varsayılan", "デフォルト", "默认", "기본값")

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
row("Default stack limit {0}", "Limite par défaut {0}", "Límite predeterminado {0}", "Limite padrão {0}", "Domyślny limit {0}", "Лимит по умолчанию {0}", "Varsayılan sınır {0}", "既定の上限 {0}", "默认堆叠上限 {0}", "기본 스택 한도 {0}")
row("Back to player settings", "Retour aux options du joueur", "Volver a los ajustes del jugador", "Voltar às opções do jogador", "Wróć do ustawień gracza", "Назад к настройкам игрока", "Oyuncu ayarlarına dön", "プレイヤー設定に戻る", "返回玩家设置", "플레이어 설정으로 돌아가기")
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
