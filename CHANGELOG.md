# Changements

Chaque version a sa Release, avec l'installateur et le zip portable. La CI met la section de la
version en tête des notes de la Release.

## 0.19.0 — 26 décembre 2026

Le retour au pilote précédent tient, et la vérification hebdomadaire voit aussi les pilotes des fabricants. Pas encore
essayé sur un vrai PC. La 0.18.0 n'a pas eu de Release : ses changements (le BIOS vérifié pour HP, Acer, MSI et
d'autres marques) arrivent avec celle-ci.

- « Revenir au pilote précédent » tient : la version retirée n'est plus proposée, ni cochée, par l'analyse suivante,
  quelle que soit sa source. Seule une plus récente l'est. « Réafficher les pilotes masqués », page Fabricants, la fait
  revenir.
- Windows Update : un pilote déjà retiré reste dans la liste, décoché et marqué « Déjà retiré », pour pouvoir le masquer
  aussi dans Windows.
- Un pilote remis par l'appli n'est plus signalé pendant 30 jours comme revenu en arrière tout seul. Le pilote d'un
  fabricant installé à la place de celui de Windows non plus : leurs numéros ne se comparent pas.
- Vérification hebdomadaire : elle cherche aussi les pilotes des fabricants dans le catalogue Microsoft, et prévient
  d'une nouvelle version de l'appli.

## 0.18.0 — 26 décembre 2026

Le BIOS vérifié pour HP, Acer, MSI et d'autres marques. Pas encore essayé sur un vrai PC.

- Carte mère : « Vérifier le BIOS » couvre aussi les PC professionnels HP, dont la liste est lue chez HP, et les
  marques qui refusent les programmes ou n'ont pas de liste (Acer, MSI, HP grand public…), par le catalogue Microsoft.
  Ce catalogue peut être en retard sur le fabricant : l'appli le dit, et ne conclut que si elle y retrouve la
  version du PC. Quand plusieurs modèles partagent le même identifiant, elle n'affiche rien plutôt que le BIOS d'un
  autre. Les cartes mères Gigabyte et ASRock vendues seules n'y sont presque jamais.
- Accueil : la colonne « Source » du rapport montre « Windows Update » en entier à la taille où la fenêtre s'ouvre.

## 0.17.0 — 26 décembre 2026

Pilotes et logiciels en même temps, BIOS et firmwares, et un installateur plus léger. Pas encore essayé sur un vrai PC.

- Mettre à jour les pilotes ne bloque plus les logiciels, et inversement : recherche, mise à jour, désinstallation et
  composants de jeu continuent pendant l'installation d'un pilote. Chaque opération a sa ligne en bas de la fenêtre,
  avec son avancement et son bouton « Arrêter ».
- Le reste (nettoyage, réparation, mesures, réglages) attend toujours la fin des opérations en cours : il toucherait
  à ce qu'un installateur utilise.
- Quand un pilote ou un logiciel demande un redémarrage, l'appli dit d'attendre si l'autre opération n'est pas finie.
- Un logiciel écarté ne revient plus dans la liste quand une analyse suit dans les deux minutes.
- Accueil : « Analyser les pilotes » reste lisible pendant une opération, au lieu d'un texte noir sur gris.
- Carte mère : « Vérifier le BIOS » donne la dernière version publiée par Lenovo, Dell ou ASUS et la compare à celle
  du PC, comme chaque analyse des pilotes. L'appli ne l'installe jamais elle-même. Quand les deux versions ne se
  comparent pas, elle le dit au lieu de deviner. Le fabricant reçoit le modèle du PC, rien d'autre.
- Windows Update : un firmware (BIOS, composant) arrivait coché comme un pilote. Il est maintenant signalé comme
  firmware, décoché, refusé sur batterie, et la confirmation prévient que rien ne l'annule.
- Un BIOS encore sur le pilote d'attente de Windows (10.0) voit maintenant sa mise à jour dans l'analyse.
- Un firmware n'est plus jamais installé par un paquet du catalogue, par la restauration d'une sauvegarde, ni par
  « Revenir au pilote précédent ».
- Carte mère : un PC Alienware a le lien vers l'assistance de Dell.
- L'installateur se sert du .NET Framework déjà présent dans Windows au lieu d'emporter un second .NET, et l'appli y
  est compressée d'un bloc : 49 Mo à télécharger au lieu de 119. L'appli installée est la même.
- Mise à jour depuis l'appli : elle verrouille aussi le fichier de configuration que Windows lit à côté de
  l'installateur, pour qu'aucun autre programme ne s'y glisse avant l'autorisation administrateur.

## 0.16.0 — 26 décembre 2026

Les plantages reliés aux pilotes. La CI confirme sous Windows la lecture du journal et des dates d'installation.
Pas encore essayés : un PC qui plante vraiment, et le retour proposé juste après une installation ratée.

- Périphériques en erreur : la page liste les écrans bleus et les redémarrages du pilote graphique des 60 derniers
  jours, avec ce que Windows met en cause : le pilote graphique, le matériel, ou rien de précis.
- Quand les plantages ont commencé dans la semaine qui suit l'installation d'un pilote, sans aucun avant, l'accueil
  le signale et la page propose « Revenir au pilote précédent ». Si Windows ne nomme pas le pilote en cause, c'est
  écrit : la date en fait une piste, pas une preuve.
- Après une installation, un périphérique qui marchait et ne marche plus est signalé aussitôt, avec le retour à son
  pilote précédent.
- « Copier le diagnostic » joint les 20 derniers plantages.

## 0.15.2 — 26 décembre 2026

Finitions de l'interface, faites et vérifiées sur les captures de la CI. Pas encore vues sur un vrai PC.

- Tableaux : le texte ne colle plus au bord de la carte, et chaque titre de colonne est aligné sur ses cellules.
- Réglages : une option laissée comme Windows l'a mise porte un rond gris et non plus un triangle d'alerte, gardé
  pour ce qui est vraiment à corriger. « Déjà réglé » est un texte, plus un bouton grisé.
- Textes : les nombres s'accordent (« 1 pilote installé », « 3 pilotes installés ») au lieu de « pilote(s) », et une
  ligne ne se coupe plus après un guillemet ouvrant, ni avant un deux-points ou un point d'interrogation.
- Cartes : plus de ligne vide quand il n'y a rien à dire, ni de trait sans rien au-dessus. Les « Faux boosts » ont
  leur carte, comme les autres pages.
- Désinstaller : la recherche passe au-dessus de la liste, et le titre tient sur une ligne.
- Anciennes versions et Composants de jeu : la carte vide dit quoi faire, ou ce qui est en cours.
- Sauvegarde : « Sauvegarder… » est à droite, comme l'action principale des autres pages.
- Menu : un trait sépare Journal et Paramètres du groupe « Logiciels ».
- Pages : le contenu garde sa largeur, que la barre de défilement soit là ou non.

## 0.15.1 — 26 décembre 2026

Corrections trouvées en relisant le code et les captures de la CI. Des tests couvrent winget, le catalogue, les
cfg, Recall et les textes de l'installateur. La CI confirme sous Windows que la corbeille répond, et montre les
tableaux, la page Démarrage et l'installateur. Pas encore essayés sur un vrai PC : Recall, un cfg avec accents,
winget en panne et la mise à jour de l'appli par elle-même.

- Nettoyage : la corbeille était toujours dite vide, et « Vider la corbeille » restait grisé. La correction de la
  0.13.2 donnait au shell une structure de 20 octets, la bonne taille en 32 bits seulement ; il en attend 24. Quand
  Windows ne répond pas, la page le dit au lieu d'annoncer une corbeille vide.
- Confidentialité : le réglage Recall échouait à chaque fois, car Windows réserve cette clé aux administrateurs. Il
  passe maintenant par l'autorisation administrateur et vaut pour tout le PC.
- Logiciels : quand winget échoue, l'accueil et la page le disent, avec la raison ou le code, au lieu d'annoncer que
  tout est à jour. La phrase de fin de winget n'est plus comptée comme un logiciel illisible.
  « Réafficher » accepte un épinglage déjà retiré à la main ; il restait bloqué dans la liste.
- Réglages de jeu : un fichier cfg enregistré dans l'encodage de Windows garde ses accents ; ils étaient perdus à
  l'écriture. Les composants de jeu manquants s'affichent même si winget ne répond pas.
- Fabricants : une version masquée ne revient plus par son paquet prévu pour une autre version de Windows.
- Points de restauration : une création refusée par Windows n'est plus dite réussie parce qu'un point de moins de
  24 h existe.
- Disques : après « Usure et température », l'encadré d'alerte et la case de l'accueil tiennent compte de l'usure.
- Inventaire : un périphérique sans pilote affiche « Aucun pilote » et non « OK ».
- Tableaux : un texte trop long finit par « … », avec le texte entier dans l'info-bulle. Au démarrage, la colonne
  « Commande » reste lisible dans une fenêtre étroite, et une appli du Store affiche son nom au lieu de
  « ms-resource:… ».
- Vérification hebdomadaire : la liste des pilotes à problème est lue avant la recherche, et la fenêtre ouverte
  depuis la notification suit le thème de Windows.
- Mise à jour de l'appli : le téléchargement affiche son pourcentage, et l'appli ne demande plus s'il faut
  interrompre l'opération au moment d'installer.
- Installateur : il vouvoie, comme l'appli. La dernière page indique le raccourci vraiment créé. Avant de
  désinstaller, il prévient que les valeurs d'origine des réglages de Windows seront effacées.

## 0.15.0 — 25 décembre 2026

- Installateur : un assistant maison en quatre pages (Bienvenue, Options, Installation, Terminé), d'après la
  maquette, remplace Inno Setup. Même dossier (Program Files), mêmes choix (mettre à jour, réparer, revenir en
  arrière, désinstaller), plus un raccourci du Bureau en option. Un seul fichier, qui contient l'appli.
  Les options `/VERYSILENT`, `/SUPPRESSMSGBOXES`, `/NORESTART` et `/LOG=` marchent toujours.
  Écrit en Windows Forms : rien n'est déballé dans le dossier temporaire au lancement, comme l'appli.
  Installé, réparé et désinstallé pour de vrai sous Windows par la CI. Une installation faite avec Inno Setup
  (0.14.1 et avant) est reprise comme une mise à jour ; ce passage n'a pas encore été essayé sur un vrai PC.
- Inventaire : dans une fenêtre étroite (moins de 1200 px environ), le titre s'écrivait une lettre par ligne et la
  liste sortait de l'écran. La recherche et le filtre sont maintenant juste au-dessus de la liste.
- Accueil : « Démarrage » n'est plus coupé dans une fenêtre étroite (le texte gris se raccourcit à sa place, entier
  dans l'info-bulle), et la barre de défilement ne passe plus sur le bouton « Analyser les pilotes ».
  Les cases à cocher du rapport ne sont plus rognées.
- Fabricants : le nom du périphérique garde au moins 150 px ; il tombait à 70 dans une fenêtre étroite.

## 0.14.1 — 8 décembre 2026

- Interface : un style `CardHeading` (titre de carte) et un style `SubHeading` remplacent 17 titres dont la
  taille était écrite à la main. Aucun changement visible : mêmes tailles, un seul endroit à modifier.
- Accueil : le nombre de pilotes à mettre à jour devient le message principal, avec les chiffres de l'analyse
  dessous ; les quatre autres contrôles (logiciels, démarrage, sécurité, disques) passent de la bande du bas
  à une liste à droite. Non vu à l'écran : la mise en page est écrite d'après la maquette, sans lancer l'appli.
- Menu : le nombre de mises à jour en attente s'affiche à droite de « Windows Update » et de « Mises à jour » ;
  les titres de groupe passent à 12 px. La ligne de la page ouverte (fond et trait bleu) existait déjà.
- Disques : un encadré au-dessus du tableau nomme les disques à surveiller (état, usure).

## 0.14.0 — 8 décembre 2026

- Disques : un SSD qui se dit « bon » mais a usé 80 % de son endurance est maintenant signalé à surveiller.
- Pilotes réseau, son, Bluetooth et stockage : si la version baisse (mise à jour de Windows, programme),
  la page Réglages de jeu le signale pendant 30 jours, comme pour la carte graphique.
- Paramètres : « Exporter » et « Importer » sauvent la langue, le type de pilote NVIDIA, la vérification
  hebdomadaire et les pilotes de fabricants masqués. Le fichier est vérifié en entier avant tout usage.
  Non essayé sous Windows : les boîtes de dialogue et la lecture des pilotes réels.
- Installateur NVIDIA refusé : le message n'affirme plus « pas signé par NVIDIA » quand la vérification
  de révocation a simplement échoué hors ligne.

## 0.13.3 — 8 décembre 2026

- Installation des pilotes du fabricant par l'assistant administrateur : une erreur imprévue sur un pilote
  est comptée comme l'échec de ce pilote, au lieu de perdre le compte rendu des pilotes déjà installés.
- Actions administrateur : la protection du dossier de l'application vérifie tous les dossiers au-dessus,
  pas seulement le dossier parent (un dossier supérieur modifiable permettait de remplacer l'ensemble).
  Non testé sous Windows : une copie installée dans Program Files doit rester autorisée.

## 0.13.2 — 8 décembre 2026

Corrections trouvées en relisant le code des versions précédentes :

- Nettoyage : la corbeille n'était peut-être jamais comptée (structure du shell mal alignée) :
  « Vider la corbeille » restait grisé.
- Sauvegarde : choisir un dossier qui n'en est pas une (un disque, son profil) est refusé tout de
  suite au lieu de parcourir tout le disque, et ne plante plus. Un lien déposé dans la sauvegarde
  n'est plus suivi à la copie.
- Mises à jour : « Réafficher » garde en liste les logiciels dont l'épinglage n'a pas pu être retiré,
  au lieu de les oublier.
- Jeux Epic : chemins écrits avec des « / » normalisés (le réglage de carte dédiée n'était pas vu
  par Windows), et un fichier d'installation illisible n'écarte plus tous les jeux Epic.
- Réparer Windows : le verdict nomme DISM et SFC quand les deux échouent, au lieu de dire que SFC a
  vérifié les fichiers.
- Un lien ou un réglage Windows qui refuse de s'ouvrir (stratégie, pas de gestionnaire) est dit dans
  la barre d'état au lieu de planter.

## 0.13.1 — 8 décembre 2026

Corrections trouvées en relisant le code des dernières versions :

- Certificats Secure Boot : l'état est lu aux deux endroits où Windows peut le garder, et
  « en cours » n'est plus présenté comme un problème.
- Écritures du pilote : le message est conditionnel (le compteur de Windows compte aussi les
  échanges internes), et la mesure ne retarde plus la page.
- Performances : le plus gros écrivain est un processus, plus la somme des `svchost` ou `chrome`.
- Pilote graphique « rétrogradé » : un retour à l'affichage de base de Microsoft après une
  installation ratée n'est plus pris pour un ancien pilote remis. Les RTX professionnelles (A2000,
  Quadro) ne reçoivent plus la remarque sur Windows 10.
- Vérification hebdomadaire : un échec passager de l'inventaire n'efface plus le souvenir d'un
  pilote déjà signalé. La liste des versions à éviter est téléchargée une fois pour tous, et un
  échec n'est plus retenté à chaque analyse.

## 0.13.0 — 8 décembre 2026

- Sécurité : l'état des certificats Secure Boot de 2023, que Microsoft remplace depuis
  l'expiration de ceux de 2011 (juin et octobre 2026). Sans eux, le PC démarre comme avant mais ne
  reçoit plus les correctifs de sécurité du démarrage. Lu comme Microsoft le demande
  (`UEFICA2023Status`), dit « illisible » plutôt que deviné quand Windows ne l'indique pas.
- Confidentialité : « Recall : pas de sauvegarde d'instantanés » (politique `DisableAIDataAnalysis`
  de Microsoft, Windows 11 24H2 ; documentée pour Pro, Entreprise et Éducation), annulable, hors
  « Tout optimiser » puisqu'elle efface les instantanés déjà gardés.

## 0.12.3 — 8 décembre 2026

- Windows 10 avec une GeForce RTX : l'appli dit que NVIDIA n'a plus livré de pilote de jeu pour
  Windows 10 depuis octobre 2026 (correctifs de sécurité seulement, jusqu'en octobre 2029).
- La vérification hebdomadaire prévient aussi, une fois, qu'un pilote NVIDIA installé est un
  de ceux que NVIDIA a corrigés ou retirés (621.14, 621.24, 595.59), sans ouvrir l'appli.

## 0.12.2 — 8 décembre 2026

- Écritures en boucle sur le SSD chez AMD : le conseil donne la version d'Adrenalin de chaque
  famille de cartes, RX 400, RX 500 et Vega comprises (26.12.1), d'après la presse.

## 0.12.1 — 8 décembre 2026

**Pilotes graphiques**

- Écritures en boucle sur le SSD (le bug de novembre 2026 chez NVIDIA, `NVDisplay.Container.exe`,
  et chez AMD, `atieclxx.exe`) : mesurées sur 5 secondes dans les contrôles du matériel, quelle
  que soit la version du pilote.
- Un pilote NVIDIA que NVIDIA a corrigé ou retiré depuis (621.14, 621.24, 595.59) est signalé
  s'il est installé, et n'est plus proposé, ni par NVIDIA, ni par le catalogue, ni par Windows
  Update. La liste se complète sans nouvelle version, par `data/known-issues.json`.
- Un pilote graphique dont la version a baissé depuis le dernier contrôle (Windows Update en
  remet parfois un ancien) est signalé pendant 30 jours.
- Les GeForce GTX 750, 900 et 10 : dit qu'elles n'ont plus de nouveau pilote de jeu depuis octobre 2025.
- Ryzen X3D : le conseil rappelle que le pilote du cache 3D ne s'installe qu'avec le processeur en place.

**Performances**

- Le programme qui écrit le plus sur le disque est nommé au-dessus de 2 Mo/s en moyenne.

## 0.12.0 — 28 novembre 2026

**Interface**

- Les couleurs de Windows 11, claires ou sombres comme Windows, avec la couleur d'accent choisie
  dans Windows ; un changement de thème repeint la fenêtre ouverte. Nouvelle icône, sans néon.
- Page Sécurité en cartes : chaque fait, son état, et l'endroit de Windows où agir.
- « PC de guerre » s'appelle maintenant « Réglages de jeu ».

**Pilotes**

- Hors ligne, rien ne passe plus pour « à jour » : un périphérique qu'aucune source n'a pu
  vérifier est « non vérifié », et l'analyse se dit incomplète.
- Les pilotes « facultatifs » de Windows Update ne sont plus cochés ni signalés chaque semaine.
- Catalogue : seuls les paquets publiés pour la version de Windows du PC sont proposés, et un
  pilote que Windows a ajouté sans le choisir n'est plus reproposé. Masquer et réafficher sur la
  page Fabricants.
- « Arrêter », dans la barre d'état, interrompt l'analyse et les recherches.
- Le point de restauration est créé juste avant les pilotes. Si la protection du système est
  coupée, l'appli le dit et propose de l'activer.
- Sauvegarde : la version que chaque périphérique utilise, pour qu'un retour au pilote précédent
  tienne. La restauration n'accepte qu'un dossier de sauvegarde, et liste ses pilotes avant.
- Périphériques en erreur : « Chercher un pilote » ou le Gestionnaire de périphériques, selon
  le code.
- Historique : les anciens pilotes ne disparaissent plus derrière les mises à jour de Defender.

**Jeux**

- Vérifiés sur le matériel : Secure Boot et TPM 2.0 pour les anti-triche, microcode des Core
  Intel de 13e et 14e génération, jeux d'Epic, GOG et Ubisoft sur un disque dur.
- « Mesurer un jeu » laisse 15 secondes pour retourner en jeu, et sonne au début et à la fin.
- « Forcer la carte dédiée » s'annule aussi depuis le Journal.

**Système**

- Démarrage : les tâches planifiées lancées à l'ouverture de session.
- Sécurité : un redémarrage en attente pour finir des mises à jour est signalé.
- Nettoyage : corbeille, vidages de plantage de plus de 30 jours, cache de l'Optimisation de
  distribution, et fichiers aux chemins très longs.
- Réparer Windows : DISM puis SFC en un seul passage, avec un verdict pour les deux.
- Faux boosts : restauration du système, ou Windows Update, bloqués par stratégie ; Windows
  Update envoyé vers un faux serveur d'entreprise.

**Logiciels**

- winget : la raison d'un échec en clair, et une installation qui attend seulement un
  redémarrage compte comme réussie.
- « Ne plus proposer » un logiciel, par l'épinglage de winget.
- Restes de désinstallation aussi dans `%LocalAppData%\Programs`.

**Fiabilité et sécurité**

- Une seule fenêtre : relancer l'appli ramène celle qui est ouverte. Elle ne dépasse plus de
  l'écran et rouvre là où elle était.
- La notification hebdomadaire ouvre la page de ce qui est nouveau.
- Le PowerShell que lance le module administrateur ne charge que les modules de Windows : un
  module déposé dans `Documents\WindowsPowerShell\Modules` pouvait remplacer une de ses commandes.
- Le diagnostic joint le détail des erreurs inattendues ; un plantage le laisse dans `crash.txt`.

## Versions précédentes

Leurs fichiers sont dans les [Releases](https://github.com/Augaton/driver_updater/releases).
