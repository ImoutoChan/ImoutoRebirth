<p align="center"><b>EN</b> | <a href="README.RU.md"><b>RU</b></a></p>

## Important

I recently open-sourced the program that I wrote myself and used for many years. Installation instructions have been tested on a clean Windows 10 and should be ok, but if you have any problems feel free to create a discussion or an issue. I'm also planning to upload a video with a demo of the installation process in the near future, it should help a little.

- [Latest release](https://github.com/ImoutoChan/ImoutoRebirth/releases/latest)
- [Quick start](#installation)

## Content

- [What is ImoutoRebirth](#what-is-imoutorebirth)
- [What does ImoutoRebirth look like](#what-does-imoutorebirth-look-like)
  - [Imouto Navigator](#imouto-navigator)
  - [ImoutoRebirth Viewer](#imoutorebirth-viewer)
- [Installation](#installation)
- [Internal Configuration](#internal-configuration)
  - [configuration.json](#configurationjson)
- [ImoutoRebirth Architecture](#imoutorebirth-architecture)
  - [ImoutoRebirth.Room](#imoutorebirthroom)
  - [ImoutoRebirth.Arachne](#imoutorebirtharachne)
  - [ImoutoRebirth.Lilin](#imoutorebirthlilin)
  - [ImoutoRebirth.Meido](#imoutorebirthmeido)
  - [ImoutoRebirth.Harpy](#imoutorebirthharpy)
  - [ImoutoRebirth.Kekkai](#imoutorebirthkekkai)
  - [ImoutoRebirth.Tori](#imoutorebirthtori)
  - [Imouto.Viewer](#imoutoviewer)
  - [Imouto.Extensions](#imoutoextensions)

# What is ImoutoRebirth

ImoutoRebirth is a solution for organizing media files with a focus on anime images. It is inspired and deeply integrated with sites such as danbooru.donmai.us, yande.re, gelbooru.com, rule34.xxx.

I started writing it for myself many years ago because I am an avid image saver. Over time, different functions came together into a comprehensive solution, and I decided to publish it.

ImoutoRebirth will be most useful for those who love saving images (a lot of images) and then want to be able to sort through and find the ones they need, which is usually extremely challenging without tags.

Key features:

- Collections of files (images, videos, GIFs)
- Supported formats include
    - jpg, jpeg, png, bmp, tiff, apng, gif, webp, jfif
    - mp4, mov, webm, wmv, mov, m2ts, mpg, mpeg, mkv, f4v, flv, avi, m4v, swf
    - zip as pixiv ugoira
- Background search and updating of tags for your images and metadata based on file hash from danbooru, sankaku, yande.re, gelbooru, rule34
- Local search for saved files and their tags
- Bulk tagging of files
- Display of notes from boorus on local images
- Automatic download of favorites from boorus to your collection
- Highlighting of saved images in the browser

## What does ImoutoRebirth look like

There are two Windows desktop applications available for you.

### Imouto Navigator

For viewing and managing collections, and tagging. It's essentially an explorer.

![Imouto Navigator](https://raw.githubusercontent.com/ImoutoChan/ImoutoRebirth/master/Docs/Screens/Imouto%20Navigator.png "Imouto Navigator")

### ImoutoRebirth Viewer

For viewing individual images. Its use is not mandatory, you can use your favorite image viewer, but Imouto Viewer allows you to read Notes from booru (usually these are translations of text in images), view and add your own tags.

![Imouto Viewer](https://raw.githubusercontent.com/ImoutoChan/ImoutoRebirth/master/Docs/Screens/Imouto%20Viewer.png "Imouto Viewer")

# Installation

The main idea of the app is that you have different collections with media that store your images/videos. After installation, you have to set up these collections in the ImoutoNavigator app. Each collection has source folders and (optionally) a destination folder. The app monitors each source folder, takes files from there, processes them, and moves them to the destination folder. After that files will be visible in the ImoutoNavigator app. Installation itself looks like this:

1. **Download** ImoutoRebirth.exe to any folder from the [latest release](https://github.com/ImoutoChan/ImoutoRebirth/releases/latest)
2. **Run it** (this is a self-extracting 7z archive), it will unpack the application
3. Run the **install.cmd** file to launch the installation process
4. It will check if necessary dependencies are installed and if they are not, it will install them for you later
5. Fill the **accounts section** for boorus and exhentai (if you're planning to save douji here), while it's not required, the app works much better with them

    - [How to find my accounts login info?](https://github.com/ImoutoChan/ImoutoRebirth/blob/master/Docs/How%20to%20find%20my%20accounts%20login%20info.md)
     
6. Leave everything else as default, **click install** and wait (installing postgres can take up to 10 minutes)
7. Optionally, you can install the Chrome or Firefox extension, which will highlight saved images and related images. Links: [chrome](https://chrome.google.com/webstore/detail/imouto-extension/ieilellpakdngfomipoedkgfaeddfffc) [firefox](https://addons.mozilla.org/en-US/firefox/addon/imouto-extension/)

**Video guide with first launch, collection configuration, demo some features, Imouto Extensions demo**: https://youtu.be/7Gnbc3296GU

Old video guide with installation and initial configuration, while obsolete still can give you some insights: https://youtu.be/rEg0WMQgmoE

## Verify a release download

Signed releases include a `.minisig` file for each installer and archive. Keep a trusted copy of the [release public key](Source/ImoutoRebirth.Navigator/ImoutoRebirth.Navigator/Slices/Updates/imoutorebirth-release.pub).

Put the package and its matching signature in the same folder and run Minisign before opening the package. Replace `<version>` with the release version and use the extension of the file you downloaded.

```text
minisign -Vm "ImoutoRebirth-<version>.exe" -p imoutorebirth-release.pub
```

# Backups

ImoutoRebirth automatically backs up your collections, tags, notes and other library metadata together with Navigator, Viewer and service settings. You can use the archive to restore them on a clean installation. Backups are enabled on installation or the first update that includes this feature.

> **Back up images, videos and other collection files separately.** The archive does not contain your media files.

Tori enables a Windows scheduled task at 03:00 local time every day. It runs while you are signed in, even with Navigator closed, and catches up on missed runs. Open **Navigator → Settings → Backups** to create a manual copy, verify, pin or delete archives, change the schedule or choose another drive.

The default location is `%LocalAppData%\ImoutoRebirth\Backups`. Copy your backups to another drive before reinstalling Windows. Changing the folder leaves old archives in place. The defaults keep 7 daily, 4 weekly and 12 monthly backups. Yearly, manual and pinned copies are kept indefinitely. A single archive can cover several periods.

Database dumps always include webhook URLs, which may contain tokens. Backup uses the PostgreSQL connections configured in Tori and does not create database roles or change passwords. Account export and password protection are independent and off by default. Exporting credentials without encryption exposes passwords, API keys and database connection strings to anyone who can read the archive. Store the password separately. Older backups still require their original password after a password change.

## Restoring a backup

On a clean installation, open Tori, choose **Restore from backup** on the **Prerequisites** screen and select a trusted `.imoutorebirth.backup` file or folder. Database dumps can execute SQL. Enter the archive password if required, review the new installation settings and install. Tori restores all collections to new databases, applies migrations and lists their original paths. Reconnect unavailable drives or manage the affected collections in Navigator. Updates never restore a backup. Check your folders and run Integrity Reports in Navigator after restoring.

Open the ZIP64 file with 7-Zip to inspect `manifest.json`, `checksums.json`, desktop, service and schedule settings under `settings` and three independent PostgreSQL custom-format dumps under `databases`. Password-protected archives use ZIP AES-256. Integrity report history and MassTransit queues are excluded. The databases are captured independently and can reflect slightly different points in time.

For manual recovery, extract the archive and use a **new empty database** on a compatible PostgreSQL server. Run these commands from the extracted directory for Room.

```powershell
createdb -h localhost -U postgres imouto_room_restore
pg_restore -h localhost -U postgres -d imouto_room_restore --no-owner --no-acl --exit-on-error --single-transaction .\databases\Room.dump
```

Repeat with separate fresh databases for `Lilin.dump` and `Meido.dump`. Review paths and connection strings before applying settings on a new machine.

# Internal configuration

## configuration.json

Open **Settings → Tag Sources** in Navigator. Lilin stores the catalog, source IDs and archived entries, and aggregates parser status and connection checks from Meido, Arachne and Lamia. **Authenticated** confirms account access, **Reachable** indicates public API access, **Unconfigured** means required settings are missing, **Auth rejected** means credentials failed, and **Unavailable** means the source could not be reached.

Parser activity refreshes every 15 seconds. **Pending** counts files for which Meido is waiting for a search or update result, including work in progress. **Errors** counts failed searches awaiting automatic retry. Retries for the same file count once per source. A dash indicates missing data or a local worker such as Lamia that runs outside this workflow.

Select a source. If Windows protects its settings, choose **Unlock** and approve the permission request. Edit the fields in the same panel. Leave a masked key, password or cookie blank to keep its saved value. **Test connection** checks your entries without saving them. **Save changes** updates the affected services and the installed `configuration.json` used for future upgrades, then restarts the updated Windows services. For Danbooru this includes both Arachne and Harpy. To remove an account, clear all its fields and confirm removal.

Template and default values

```json
{
  "DanbooruLogin": "",
  "DanbooruApiKey": "",
  "DanbooruUserId": "",
  "SankakuLogin": "",
  "SankakuPassword": "",
  "YandereLogin": "",
  "YandereApiKey": "",
  "Rule34UserId": "",
  "Rule34ApiKey": "",
  "RoomPort": "11301",
  "LilinPort": "11302",
  "KekkaiPort": "11303",
  "HarpySavePath": "",
  "HarpyFavoritesSaveJobRepeatEveryMinutes": "1",
  "KekkaiAuthToken": "",
  "LilinConnectionString": "Server=localhost;Port=5432;Database=LilinProd;User Id=postgres;Password=postgres;",
  "MeidoConnectionString": "Server=localhost;Port=5432;Database=MeidoProd;User Id=postgres;Password=postgres;",
  "RoomConnectionString": "Server=localhost;Port=5432;Database=RoomProd;User Id=postgres;Password=postgres;",
  "MassTransitConnectionString": "Server=localhost;Port=5432;Database=masstransit;User Id=postgres;Password=postgres;",
  "MeidoMetadataActualizerRepeatEveryMinutes": "5",
  "MeidoFaultToleranceRepeatEveryMinutes": "10080",
  "MeidoFaultToleranceIsEnabled": "true",
  "InstallLocation": "C:\\Program Files\\Imouto",
  "OpenSearchUri": "http://localhost:9200/",
  "ExHentaiIpbMemberId": "",
  "ExHentaiIpbPassHash": "",
  "ExHentaiIgneous": "",
  "ExHentaiUserAgent": "",
  "GelbooruApiKey": "",
  "GelbooruUserId": ""
}
```

| Parameter                                 | Required | Comment |
|-------------------------------------------|----------|---------|
| DanbooruLogin                             |          | Optional but recommended, only if you want ImoutoRebirth to search tags for your files in danbooru |
| DanbooruApiKey                            |          | Optional but recommended, you can find it at the end of your danbooru profile page, API Key row |
| DanbooruUserId                            |          | Optional but recommended, your numeric danbooru user id: the ID row at the top of your profile page (or the number in your profile url https://danbooru.donmai.us/users/<id>). Danbooru requires it in the api user agent, without it some requests fail with 403 |
| SankakuLogin                              |          | Optional, your sankaku login |
| SankakuPassword                           |          | Optional, your sankaku password |
| YandereLogin                              |          | Optional but recommended, only if you want ImoutoRebirth to search tags for your files in yandere |
| YandereApiKey                             |          | Optional but recommended, you can find it in Profile / Settings |
| RoomPort                                  | *        | Room service will be exposed through this port |
| LilinPort                                 | *        | Lilin service will be exposed through this port |
| KekkaiPort                                | *        | Kekkai service will be exposed through this port |
| HarpySavePath                             |          | Optional, the service will automatically save your likes from configured boorus to this path. If you point it to one of your collection source folders, you will get liked images from booru automatically |
| HarpyFavoritesSaveJobRepeatEveryMinutes   | *        | Interval in minutes, in which the service will check for new liked images |
| KekkaiAuthToken                           | *        | Place here random string (you can generate new guid or something) |
| LilinConnectionString                     | *        | Connection string for Lilin service to the postgres database |
| MeidoConnectionString                     | *        | Connection string for Meido service to the postgres database |
| RoomConnectionString                      | *        | Connection string for Room service to the postgres database |
| MassTransitConnectionString               | *        | Connection string for MassTransit SQL transport (replacement for rabbit mq) |
| MeidoMetadataActualizerRepeatEveryMinutes | *        | Meido service will request actualization from Danbooru and Yandere in a specified interval |
| MeidoFaultToleranceRepeatEveryMinutes     | *        | Meido service will request tags for failed files in a specified interval |
| MeidoFaultToleranceIsEnabled              | *        | Meido service will repeat tag request for a failed file |
| InstallLocation                           | *        | Installation location for ImoutoRebirth |
| OpenSearchUri                             |          | Optional, logging to open search |
| ExHentaiIpbMemberId                       |          | Optional, ExHentai cookie ipbMemberId value |
| ExHentaiIpbPassHash                       |          | Optional, ExHentai cookie ipbPassHash value |
| ExHentaiIgneous                           |          | Optional, ExHentai cookie igneous value |
| ExHentaiUserAgent                         |          | Optional, user agent to use for ExHentai requests |
| GelbooruApiKey                            |          | Optional, your Gelbooru API key |
| GelbooruUserId                            |          | Optional, your Gelbooru user id |
| Rule34UserId                              |          | Optional, your Rule34 user id |
| Rule34ApiKey                              |          | Optional, your Rule34 API key |

## ImoutoRebirth Architecture

Beyond the two applications mentioned earlier, ImoutoRebirth internally consists of multiple services, each with its own function. These will be installed automatically, and no particular knowledge about them is required. However, for the inquisitive, this section describes the inner workings and purposes of different services, as well as their dependencies. If you follow the installation instructions above, these services will be automatically installed as Windows Services. The system also requires PostgreSQL to operate. You can install it independently or use the scripts provided with each release.

You can view the basic architecture and the interaction of services in greater detail in [this diagram](https://drive.google.com/file/d/1MD8NAIeuV8u_wt9HWjdUUrcOaiZOMNBF/view?usp=drive_link), open it with diagrams.net or draw.io.

### ImoutoRebirth.Room
This service is responsible for interacting with the file system. It is the one that stores your collections, moves files, checks for duplicates, calculates and compares md5 hashes. Configuring collections from Imouto Navigator calls methods specifically in it.

### ImoutoRebirth.Arachne
This service handles interactions with the outside world and collects tags and metadata. Receiving tasks asynchronously (for instance, when you save a new file), it accesses the known sites and downloads tags, notes, and metadata from them. It also manages tag updates, tracking changes that the sites typically publish as a feed. Ideally, you should always have up-to-date tags locally, just like on the websites.

### ImoutoRebirth.Lilin
This service is responsible for storing and searching tags. The results of Arachne's work and the tags you add yourself are stored here.

### ImoutoRebirth.Meido
This coordinating service monitors the processes occurring in the system and assigns tasks to Arachne for searching or updating tags.

### ImoutoRebirth.Harpy
This mini-service downloads favs from your site accounts and stores them in the specified folder.

### ImoutoRebirth.Kekkai
This API gateway proxies requests to internal services and allows you to check whether specific images are stored in the system. For example, Imouto Extensions uses it.

### ImoutoRebirth.Tori
This service won't run or be installed in your system, as it's an updater service for the new version.

### Imouto.Viewer
The app that you can use to browse images individually, supports local tags, notes, slideshow, fixed zoom, and more.

### Imouto.Extensions
[Chrome extension](https://chrome.google.com/webstore/detail/imouto-extension/ieilellpakdngfomipoedkgfaeddfffc) | [Firefox extension](https://addons.mozilla.org/en-US/firefox/addon/imouto-extension/), will highlight saved and related images.
