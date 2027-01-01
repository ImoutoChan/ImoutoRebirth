# Unreleased

### Navigator

* Open **Settings → Tag Sources** to check connections, see parser activity, pending files and history status, and edit built-in accounts in the same panel. **Test connection** tries your changes before you save them. Saving updates the affected services, `configuration.json`, and restarts updated Windows services.
* Show the first thumbnails sooner in large collections by loading the gallery while the main window opens. Panels such as **Settings** and **Backups** now load when you first open them.

### Viewer

* Start faster and show the first image sooner, whether you open a file directly or from Navigator. When launched from Navigator, Viewer loads the selected image and the list of files to browse in parallel.
* Keep Navigator’s newest-first or oldest-first order when Viewer has to rebuild the file list from search results.
* Middle-click an image to open it in PhotoCraft or Paint from the Microsoft Store. **Edit With** also detects more Photoshop installations and prefers 64-bit IrfanView when both versions are installed.
* Keep all editor buttons visible in narrow windows and show an error if an editor fails to start.

### Arachne

* Rename the **Schale** tag source to **Koakuma**, use its current API with stricter gallery matching, keep processing requests left in the old queue, and re-search existing Koakuma entries. Existing tags stay as they are if nothing new matches; new matches record Koakuma gallery ids.

# v4.31.1

### Highlights

* **Automatic backups and clean-install restore.** Back up your collections, tags, notes, and settings, then restore them with Tori on a clean installation. Back up your images, videos, and other collection files separately.
* **Custom tag sources.** Manage named sources for imported tags and notes in Navigator.
* **Signed releases.** Installer and archive downloads include Minisign signatures. Navigator verifies the installer signature before launching an in-app update.

### Navigator

* Use **Settings → Backups** to create, verify, pin, or delete backups, change the schedule and retention, or choose another folder. Password protection and account credential export are optional.
* Use **Settings → Tag Sources** to create, rename, archive, and restore custom sources. Navigator and Viewer display the names of custom sources alongside built-in sources. Creating or renaming a source requires a unique name. The tag list shows source names without their IDs and lists **Lamia** last.
* Remove tags that come from custom sources with the same delete button used for your own tags. Tags from built-in sources stay read-only.
* Press **↓** in the search box to highlight the first result in **Add tags**. Use **↑** and **↓** to move through the results, then press **Enter** to add the highlighted tag to **Selected tags**.
* Copy file paths from the gallery context menu with **Copy as path**. Selected files are copied together, one quoted path per line.
* Reorganize Settings and show a dot on the **Settings** button when an update is available.

### Viewer

* Recover settings from more legacy installation profiles. Backups also recognize these profiles.
* Remove tags that come from custom sources, and see custom source names without their IDs. The **Lamia** source is always listed last.

### Tori

* Fix a crash when opening **Accounts** if the registered installation is missing its `configuration.json`. Tori starts a fresh installation in this case and can reuse an existing PostgreSQL server. [#3](https://github.com/ImoutoChan/ImoutoRebirth/issues/3)
* Enable daily backups at 03:00 local time on installation or upgrade. Backups run while you are signed in, even with Navigator closed, and catch up on missed runs.
* Use **Restore from backup** on the **Prerequisites** screen to restore a trusted archive into fresh databases and review the original collection paths.
* Install missing .NET runtimes and PostgreSQL silently through the setup wizard.
* Start Room before Harpy so favorite downloads can check which files are already in the collection.

### Lilin

* Add API endpoints under `/tag-sources` to list, create, and update custom sources for tags and notes.

### Arachne and Meido

* Catch up on Danbooru tag history in batches and pause when Danbooru rate-limits requests. Prevent duplicate fallback searches when metadata jobs retry.

### Harpy

* Retry favorite checks while Room starts and resume on the next scheduled run if Room is still unavailable.

# v4.31.0

**If you use Danbooru, enter your numeric user ID in Tori under Accounts → Danbooru when upgrading.** Some API requests can fail with HTTP 403 without it.

### Highlights

* **Tag aliases.** Link related tags in Navigator and find images by either tag.
* **Faster browsing.** Navigator starts faster, fullscreen previews switch more smoothly, and Viewer opens images sooner.
* **BPM tags for videos.** Lamia detects tempos in video audio so you can search your collection by BPM.

![Tag aliases in Navigator](https://raw.githubusercontent.com/ImoutoChan/ImoutoRebirth/master/Docs/Screens/Tag%20Aliases%20in%20Navigator.png)

### Navigator
* **new!** Searching for a tag also finds files tagged with its directly linked aliases. Press **M** to open **Merge tags**, middle-click a search result to select the anchor tag, then middle-click other tags to add them as aliases and select **Save**.
* Add draggable behavior to the fullscreen preview
* Click a tag source name in the current file tags panel to copy its tags as text. The menu offers "Copy tags as text" (grouped by tag type, one type per line) and "Copy general tags as text" (general tags only, shown only when the source has any)
* Generate the VLC plugin cache when publishing releases to avoid loading every video plugin during cold startup
* Speed up startup by binding the completed file list, running the initial search once, and loading only file IDs and paths from Room into the existing cache
* Prepare VLC library images in parallel while loading startup data to avoid a long delay when opening the first video
* Fix freezes when switching videos quickly, keep the playback controls at the bottom while loading, and restore dragging the seek slider
* Improve GIF playback in the gallery by animating visible previews and pausing playback during scrolling.
* Make fullscreen image switching more responsive by decoding previews, including WebP, in the background and preventing stale previews or notes from replacing the current selection.
* Integrity Reports now indicates when reports are loading, when the list is empty, and when loading fails. Use **Refresh** to retry.

### Viewer
* Open some damaged JPEG files in both Viewer and Navigator using a fallback decoder.
* Click a tag source name in the tags panel to copy its tags as text. The menu offers "Copy tags as text" (grouped by tag type, one type per line) and "Copy general tags as text" (general tags only, shown only when the source has any)
* Add alphanumeric sorting for file enumeration
* Show the tags panel automatically when an image has displayable tags. Press T to force it open or closed. The choice persists across restarts. Select Automatic in Settings to restore automatic visibility.
* Carry forward Viewer settings when upgrading from previous versions, including from an earlier installation path.
* Fix opening **Add tag** and creating new tags. Manual tags have a visible, centered remove button.
* Show a message in **Edit With** when no supported image editors are found.
* Set the default slideshow delay to three seconds.

### Lamia
* **new!** Analyze up to the first 30 minutes of video audio in 30-second windows. Lamia can save multiple detected tempos as `bpm` tags. Run **Update file metadata** in Room to populate BPM tags for existing files.
* Audio tags now come from the default audio track when a video has several

### Lilin
* **new!** Include directly linked aliases in file searches with include, exclude, and value filters. The API exposes `GET /tags/{tagId}/aliases` and `POST /tags/aliases` to read and update these links.

### Arachne
* Tori sets the default delay for Danbooru requests to 1,000 ms to help avoid HTTP 429 responses.

### ImoutoExtensions
* Version 6.0.2 restores highlighting of saved and related images in Chrome and Firefox on Danbooru and other supported sites whose content security policy blocks page requests to localhost.

### Infrastructure
* During installation and updates, the installer now makes up to 10 attempts to start a service if Windows reports a startup timeout. If the service is still starting, the installer waits up to two minutes for it to finish.
* Tori requires a dedicated installation directory and restricts access to service files and configuration.
* Updated all dependencies
* Migrate to .NET 11 and enable runtime async support.
* Make the installer derive the required .NET Desktop and ASP.NET Core runtime versions from the runtime it is running on.
* Replace AutoMapper with explicit mappings in Navigator and Viewer.

# v4.30.0

### Highlights
* **new!** Integrity reports (Settings => Integrity Reports) will analyze your collections for missing or corrupted files
* Significantly improved video slider seek experience
* Redesign FileInfo view (click to fav, double click to fav+5star)
* Add basic browser-like navigation for your searches (back/forward buttons, you can use mouse buttons too)
* Add file renaming support (RMB or F2)
* You can now update the app directly from the settings

![Imouto Navigator](https://raw.githubusercontent.com/ImoutoChan/ImoutoRebirth/master/Docs/Screens/New%20Features%20in%204.30.png "Imouto Navigator")

### Infrastructure
* Migrated to .NET 10 runtime
* Updated all dependencies

### Navigator
* Various performance improvements
* **new!** Integrity reports (Settings => Integrity Reports) will analyze your collections for missing or corrupted files
  * Supports continuations and export to the different formats (csv json)
* Significantly improved video slider seek experience
* Fixed video pause/play to trigger on click down instead of button release
* Add F5 keyboard shortcut for refresh
* Add scroll up/down buttons
* Add update button in settings
* Redesign FileInfo view
* Fix updater error when the temp folder no longer exists
* Search tag values
* Reset last played position when playing in the last 10% of the video
* Add basic browser-like navigation for your searches (back/forward buttons)
* Add file renaming support (RMB or F2). The file will be renamed both on disk and in the database. Location tags will be updated as well. Dodji metadata will also be requested for the new name.

# v4.29.1

### Highlights

* This version introduces new "create collection" window with multi-step wizard interface
* New service Lamia extracts media tags from files (codec, resolution, duration) and adds them to your files
* Pause/resume video on click in player area in Navigator

### Navigator
* Add close button for the quick tagging window
* Settings are now preserved between versions of Navigator apps
* Reformat added on date for files
* **New "create collection" with multi-step wizard interface**
* Ask for confirmation before deleting a collection in Collections view
* Pause/resume video on click in player area

### Lamia
* New service lamia, extracts media tags from files (codec, resolution, duration) and adds them to Lilin

### Room
* Add webhook upload settings to source folder configuration (enable/disable toggle and URL field)

### Infrastructure
* Add shared icon to all Windows service executables

# v4.28.2

### Highlights
* This version introduces the new install/update app
* You can call it with install.cmd, dependencies will be installed together with the app itself
* All important configurations are also available for edit from this ui now, you no longer need to edit json file
* Navigator: 
  * hot keys cheat sheet, 
  * cbr cbz archives (dodji) support
  * quick tagging improvements
* Viewer
  *  Support opening zipped galleries: zip 7z rar cbz cbr, convinient to view your dodji archives without extracting
* Auto tagging
  * Exhentai and schale are added for dodji tagging sources, please provide your credentials for them

### Infrastructure
* Migrate to .NET 9
* Update all dependencies
* Add Resqueue dashboard
* Add new videos in README for the initial launch and configuration of collections
* Fix various issues after migration to .NET 9
* New installer experience with Tori UI

### Navigator
* Add date in file info (left bottom corner)
* When you click calculate hash, it will be compared with the stored hash for the file; 
if they are different, the hash will be highlighted in red
* Support for dodji (archives or comic formats) and their previews
* Add hot keys cheat sheet in the bottom of tags view
* Add some basic animation for hot keys sheet sheet and quick tagging
* Add new tag pack set button for quick tagging
* Add reset last played positions button in settings
* Close all flyouts on escape
* Repeated T will close the tags edit flyout
* Escape to exit from flyouts
* Autofocus search tag field in tags edit
* Fix the bug in quick add tags when different sets have the same key
* Add ctrl shift space hotkey for quick tagging to select the previous tag pack set

### Viewer
* Support opening zipped galleries: zip 7z rar cbz cbr etc It will be extracted to a temporary folder and opened 
as a folder. You can set up ImoutoViewer as a default app to open cbz for example.

### Room
* File formats are only checked if the file has a supported image extension. So it means you are no longer required
to create 2 different source folder entries with and without this flag.

### Arachne
* ExHentai support as tags provider for files (.zip, .rar, .7z, .tar, .ace, .cbz, .cbr, .cb7, .cbt, .cba)
* Fill the login data in the config from cookies
* Improve ExHentai search and selection metadata capabilities
* Add gelbooru settings, since you can no longer use their api without an account

# 4.26.1

### Infrastructure
* Fix the issue with migrating masstransit schema, now it will be done automatically

# 4.26.0

### Infrastructure
* Some dependencies were updated
* You have to delete all db functions in masstransit sql transport database in order for its migrations to work.
* Improve open telemetry support:
  * Use otel-collector
  * Remove Jaeger/Prometheus exporters
  * Add docker compose and configurations to run:
    * otel-collector
    * jaeger
    * prometheus
* Don't deploy after failed build in BuildAndDeploy.ps1 file
* Some dependencies were updated v2
* Use central package versioning

### Navigator
* Add order mode to the settings with the ability to list new entries first
* Fix crash on non-webp images that have webp extension
* Pause preview video when opening full screen preview
* Remember video timing when switching between preview and fullscreen preview
* Fix source deletion in the collection settings
* Improve splashscreen
* Migrate project to CommunityToolkit.Mvvm
* New tool: quick tagging, CTRL+Q to open
* Show splashscreen longer until the app is fully loaded

### Arachne
* Add availability check service that will stop consumers when it's search engine isn't available

### Room
* Create activity for each PeriodicJob
* Improve rapid run scenario
* Remove periodic jobs, use file system watcher instead to track changes in source folders
* Optimize checking for existing files in one-folder scenario (1 db query instead of 1 per file)
* Fix crashes in FileSystemWatcherEventStream

### Lilin
* Optimize db queries for saving new parsed tags

# 4.25.0

### Arachne
* Ignore old and expired LoadTagHistory and LoadNoteHistory commands from mass transit

### Navigator
* Fix webp previews in the list view
* Add button to enable/disable imouto pics upload in Room

### Viewer
* Add jfif to the list of supported image formats

### Room
* Add in-memory settings to enable/disable imouto pics upload and api for it
* Add tests for the imouto pics upload settings

# 4.24.0

### Navigator
* Move extensions to common project
* Add settings for auto shuffle on every reload (default: false)
* Improve startup performance
* Clean up warnings and enable TreatWarningsAsErrors
* Support WebP format in FullScreenPreview
* Add splashscreen
* Show notes in full screen preview
* Fix duplicates in TagsEditVM when clicking right mouse button on image tag

### Harpy
* Add ability to download faved danbooru pictures through gelbooru
* Ignore banned posts without exceptions

### Infrastructure
* Simplify nswag generated clients
* Add incremental source generator for generating Add*WebApiClients methods
* Auto sign all commits and tags
* Remove RabbitMq and migrate to the new MassTransit SQL Transport

### Viewer
* Fix infinite loading
* Fix set association for image file types

### Room
* Remove quartz from Room and use simple PeriodicRunnerHostedService

# 4.23.0

### Navigator
* Add a command to revert selected items to the previous version,
so you can fix you mistake if you accidentally miss clicked
* Add pixel size to the file status window for images and ugoira
* Now you can scroll images with mouse wheel even when mouse cursor is not on the image itself
* Add popular character tags in tags editor
* Add selected files count to the status bar
* Change title bar to show file name in full screen preview mode
* Add time/length for videos in full screen preview mode
* Ignore unhandled exception in App.cs
* Refactor code style in several common converter and behaviors

### Arachne
* Update packages

### Lilin
* Fix error in searching tags by contains query string
* Add integration tests

### Infrastructure
* Move ImoutoRebirth.Hasami to its own folder

# 4.22.0

### Infrastructure
* Add hotkey descriptions for Viewer and Navigator desktop apps
* Upgrade to net 8.0

### Navigator
* Add an option to create tag as counter
* When adding tag to file automatically set value to Counter:1 
if tag is counter

### Lilin
* Add Options field to the tag entity to store counter flag

### Room
* Refactor entire service to DDD style architecture

# 4.20.0

### Infrastructure
* Optimize release notes 

### Navigator
* Add tag "my wallpapers" to the file when setting wallpaper 
from context menu
* Add counter tags initial support: you have to create tag 
with value "Counter:0",then you can increase it in left tags window
* Fixed bug with deletion of user tags with custom value

# 4.19.3

### Room
* Add cancellation support for room controllers
* Add separate query for filter exising file hashes
* Add memory cache for this filter

### Lilin
* Add memory cache for RelativesBatchQuery

### ImoutoExtensions
* Remove oboe and use simple fetch with AbortController

### Infrastructure
* Add changelog file
* Add build step to create release notes body based on latest changelog
