import java.io.File
import java.nio.file.Files
import java.util.Properties
import org.gradle.api.DefaultTask
import org.gradle.api.GradleException
import org.gradle.api.file.ConfigurableFileCollection
import org.gradle.api.file.DirectoryProperty
import org.gradle.api.provider.Property
import org.gradle.api.provider.ListProperty
import org.gradle.api.tasks.Input
import org.gradle.api.tasks.InputFiles
import org.gradle.api.tasks.OutputDirectory
import org.gradle.api.tasks.PathSensitive
import org.gradle.api.tasks.PathSensitivity
import org.gradle.api.tasks.TaskAction

abstract class VerifyReleaseConfiguration : DefaultTask() {
    @get:Input
    abstract val keystorePath: Property<String>

    @get:Input
    abstract val credentialsComplete: Property<Boolean>

    @get:Input
    abstract val productionDomain: Property<Boolean>

    @get:Input
    abstract val releaseAuditRequired: Property<Boolean>

    @get:Input
    abstract val releaseAuditPath: Property<String>

    @TaskAction
    fun verify() {
        require(File(keystorePath.get()).isFile) {
            "Release signing keystore is required."
        }
        require(credentialsComplete.get()) {
            "Complete release signing credentials are required."
        }
        require(productionDomain.get()) {
            "Release builds must use the production FWDTT domain."
        }
        require(
            !releaseAuditRequired.get() ||
                File(releaseAuditPath.get()).let { it.isFile && it.canExecute() }
        ) {
            "The local release audit is required but unavailable."
        }
    }
}

abstract class VerifyProtocolCoreLibraries : DefaultTask() {
    @get:Input
    abstract val protocolCoresPath: Property<String>

    @get:Input
    abstract val supportedAbis: ListProperty<String>

    @get:InputFiles
    @get:PathSensitive(PathSensitivity.RELATIVE)
    abstract val protocolCoreFiles: ConfigurableFileCollection

    @TaskAction
    fun verify() {
        val root = File(protocolCoresPath.get())
        val layoutFile = root.resolve("layout.json")
        if (!layoutFile.isFile) {
            logger.lifecycle("No protocol_cores/layout.json; skipping protocol core verification.")
            return
        }

        val abiDirs = supportedAbis.get().toSet()
        val json = groovy.json.JsonSlurper().parse(layoutFile) as? Map<*, *>
            ?: throw GradleException("Invalid protocol core layout")
        val libraries = json["libraries"] as? List<*> ?: emptyList<Any>()
        val namesByAbi = abiDirs.associateWith { mutableSetOf<String>() }
        val seen = mutableSetOf<String>()

        for (entry in libraries) {
            val library = entry as? Map<*, *>
                ?: throw GradleException("Invalid protocol core entry")
            val abi = library["abi"] as? String ?: continue
            val name = library["name"] as? String ?: continue
            val relative = library["relative"] as? String ?: continue
            if (abi !in abiDirs) continue

            if (!root.resolve(relative).isFile) {
                throw GradleException("Protocol core missing for $abi: $relative")
            }
            namesByAbi.getValue(abi).add(name)
            seen += "$abi/$name"
        }

        for ((abi, names) in namesByAbi) {
            for (name in names) {
                if (!root.resolve("lib/$abi/$name").isFile) {
                    throw GradleException("Protocol core $name not packaged for $abi")
                }
            }
        }
        logger.lifecycle("Protocol cores verified: ${seen.size}")
    }
}

abstract class VerifyVersionSynchronization : DefaultTask() {
    @get:Input
    abstract val repositoryPath: Property<String>

    @get:InputFiles
    @get:PathSensitive(PathSensitivity.RELATIVE)
    abstract val versionFiles: ConfigurableFileCollection

    @TaskAction
    fun verify() {
        val root = File(repositoryPath.get())
        val contract = root.resolve("server-installer/compatibility-contract.env")
        if (!contract.isFile || Files.isSymbolicLink(contract.toPath())) {
            throw GradleException("FAIL: синхронизация версий: нет канонического контракта")
        }

        fun capture(file: File, regex: Regex, label: String): String {
            val matches = file.readLines(Charsets.UTF_8).mapNotNull { regex.matchEntire(it)?.groupValues?.get(1) }
            if (matches.size != 1) {
                throw GradleException("FAIL: синхронизация версий: не удалось прочитать $label")
            }
            return matches.single()
        }

        fun requireMatch(condition: Boolean, message: String) {
            if (!condition) throw GradleException("FAIL: синхронизация версий: $message")
        }

        val serverVersion = capture(contract, Regex("WDTT_SERVER_VERSION=\"([0-9]+)\""), "WDTT_SERVER_VERSION")
        val androidBuild = root.resolve("app/build.gradle.kts")
        val appVersion = capture(androidBuild, Regex("\\s*val\\s+appVersionName\\s*=\\s*\"([0-9]+)\"\\s*"), "appVersionName")
        val appCode = capture(androidBuild, Regex("\\s*val\\s+appVersionCode\\s*=\\s*([0-9]+)\\s*"), "appVersionCode")
        val androidCode = capture(androidBuild, Regex("\\s*versionCode\\s*=\\s*([0-9]+)\\s*"), "Android versionCode")
        requireMatch(appVersion == serverVersion, "appVersionName=$appVersion, сервер=$serverVersion")
        requireMatch(appCode == serverVersion, "appVersionCode=$appCode, сервер=$serverVersion")
        requireMatch(androidCode == appCode, "Android versionCode=$androidCode, appVersionCode=$appCode")

        val server = root.resolve("server.go").readText(Charsets.UTF_8)
        requireMatch(
            Regex("wdttServerVersion\\s*=\\s*\"${Regex.escape(serverVersion)}\"").containsMatchIn(server),
            "server.go не соответствует версии $serverVersion"
        )
        val deploy = root.resolve("app/src/main/assets/deploy.sh").readLines(Charsets.UTF_8)
        requireMatch("readonly WDTT_SERVER_VERSION=\"$serverVersion\"" in deploy, "Android-установщик не соответствует версии $serverVersion")

        val installerFile = root.resolve("server-installer/install.sh")
        val installer = installerFile.readLines(Charsets.UTF_8)
        requireMatch("readonly SUPPORTED_SERVER_VERSION=\"$serverVersion\"" in installer, "ручной установщик не соответствует версии $serverVersion")
        requireMatch(
            "internal const val SERVER_UPDATE_TARGET_VERSION = $serverVersion" in
                root.resolve("app/src/main/java/com/wdtt/plus/ui/ServerUpdateSafety.kt").readLines(Charsets.UTF_8),
            "защита Android-деплоя не соответствует версии $serverVersion"
        )
        requireMatch(
            "    public const int ServerVersion = $serverVersion;" in
                root.resolve("windows/src/Fwdtt.Admin/ServerDeploy.cs").readLines(Charsets.UTF_8),
            "Windows-деплой не соответствует версии $serverVersion"
        )

        val installerVersion = capture(installerFile, Regex("readonly INSTALLER_VERSION=\"([0-9]+\\.[0-9]+\\.[0-9]+)\""), "версию ручного установщика")
        val readmeIntro = root.resolve("server-installer/README.md").readLines(Charsets.UTF_8).take(16).joinToString("\n")
        requireMatch("`wdtt-server` версии `$serverVersion`" in readmeIntro, "инструкция ручной установки указывает другую версию сервера")
        requireMatch("автономный установщик `$installerVersion`" in readmeIntro, "инструкция ручной установки указывает другую версию скрипта")
        val bundleName = "FWDTT-server-v${serverVersion}-installer-${installerVersion}-linux-amd64.tar.gz"
        val readme = root.resolve("server-installer/README.md").readLines(Charsets.UTF_8)
        requireMatch(bundleName in readme, "имя серверного архива в инструкции не соответствует выпуску")
        requireMatch("$bundleName.sha256" in readme, "имя контрольной суммы в инструкции не соответствует выпуску")

        val changelogVersion = root.resolve("CHANGELOG.md").useLines(Charsets.UTF_8) { lines ->
            lines.mapNotNull { Regex("^## v([0-9]+).*").matchEntire(it)?.groupValues?.get(1) }.firstOrNull()
        }
        requireMatch(changelogVersion == serverVersion, "верхняя версия CHANGELOG=$changelogVersion, ожидается $serverVersion")
        logger.lifecycle("Совместимость версий подтверждена: приложение и сервер v$serverVersion, ручной установщик $installerVersion.")
    }
}

abstract class BuildAndroidNativeClient : DefaultTask() {
    @get:Input
    abstract val goClientPath: Property<String>

    @get:Input
    abstract val androidSdkPath: Property<String>

    @get:Input
    abstract val ndkHostTags: ListProperty<String>

    @get:Input
    abstract val compilerSuffix: Property<String>

    @get:InputFiles
    @get:PathSensitive(PathSensitivity.RELATIVE)
    abstract val goSources: ConfigurableFileCollection

    @get:OutputDirectory
    abstract val nativeLibrariesDirectory: DirectoryProperty

    @TaskAction
    fun build() {
        val sdk = androidSdkPath.get().takeIf(String::isNotBlank)?.let(::File)
            ?: throw GradleException("Android SDK not found. Set sdk.dir in local.properties or ANDROID_HOME.")
        val ndkRoot = sdk.resolve("ndk")
        val ndk = ndkRoot.listFiles()?.filter(File::isDirectory)?.maxByOrNull { versionKey(it.name) }
            ?: throw GradleException("Android NDK not found under ${ndkRoot.absolutePath}.")
        val host = ndkHostTags.get().firstOrNull { tag ->
            val bin = ndk.resolve("toolchains/llvm/prebuilt/$tag/bin")
            bin.resolve("clang.exe").isFile || bin.resolve("clang").isFile
        } ?: throw GradleException("No usable NDK host toolchain found under ${ndk.absolutePath}.")
        val bin = ndk.resolve("toolchains/llvm/prebuilt/$host/bin")
        val outputRoot = nativeLibrariesDirectory.get().asFile
        val suffix = compilerSuffix.get()

        val targets = listOf(
            Triple("arm64-v8a", "arm64", "aarch64-linux-android29-clang"),
            Triple("armeabi-v7a", "arm", "armv7a-linux-androideabi29-clang"),
            Triple("x86_64", "amd64", "x86_64-linux-android29-clang")
        )
        for ((abi, goArch, compilerName) in targets) {
            val compiler = bin.resolve("$compilerName$suffix")
            if (!compiler.isFile) throw GradleException("Android NDK compiler missing for $abi: ${compiler.absolutePath}")
            val output = outputRoot.resolve("$abi/libclient.so")
            if (!output.parentFile.isDirectory && !output.parentFile.mkdirs()) {
                throw GradleException("Could not create native output directory: ${output.parentFile}")
            }

            val command = listOf(
                "go", "build", "-buildvcs=false", "-trimpath",
                "-ldflags=-s -w -checklinkname=0 -linkmode=external -extldflags=-Wl,-z,max-page-size=16384",
                "-buildmode=pie", "-o", output.absolutePath, "."
            )
            val process = ProcessBuilder(command)
                .directory(File(goClientPath.get()))
                .inheritIO()
            process.environment().apply {
                put("GOOS", "android")
                put("GOARCH", goArch)
                put("CGO_ENABLED", "1")
                put("CC", compiler.absolutePath)
                if (abi == "armeabi-v7a") put("GOARM", "7") else remove("GOARM")
            }
            val exitCode = process.start().waitFor()
            if (exitCode != 0) throw GradleException("Go Android native build failed for $abi (exit $exitCode).")
        }
    }

    private fun versionKey(value: String): String =
        Regex("[0-9]+").findAll(value).joinToString("") { it.value.padStart(10, '0') }
}

abstract class VerifyAndroidNativeAlignment : DefaultTask() {
    @get:Input
    abstract val androidSdkPath: Property<String>

    @get:Input
    abstract val nativeLibraryRoot: Property<String>

    @get:Input
    abstract val ndkHostTags: ListProperty<String>

    @get:InputFiles
    @get:PathSensitive(PathSensitivity.RELATIVE)
    abstract val nativeLibraries: ConfigurableFileCollection

    @TaskAction
    fun verify() {
        val sdk = androidSdkPath.get().takeIf(String::isNotBlank)?.let(::File)
            ?: throw GradleException("Android SDK not found; cannot verify native library alignment.")
        val ndkRoot = sdk.resolve("ndk")
        val ndk = ndkRoot.listFiles()?.filter(File::isDirectory)?.maxByOrNull {
            Regex("[0-9]+").findAll(it.name).joinToString("") { match -> match.value.padStart(10, '0') }
        } ?: throw GradleException("Android NDK not found under ${ndkRoot.absolutePath}.")
        val host = ndkHostTags.get().firstOrNull { tag ->
            val bin = ndk.resolve("toolchains/llvm/prebuilt/$tag/bin")
            bin.resolve("llvm-readelf.exe").isFile || bin.resolve("llvm-readelf").isFile
        } ?: throw GradleException("NDK llvm-readelf not found under ${ndk.absolutePath}.")
        val bin = ndk.resolve("toolchains/llvm/prebuilt/$host/bin")
        val readelf = listOf("llvm-readelf.exe", "llvm-readelf")
            .map(bin::resolve).firstOrNull(File::isFile)
            ?: throw GradleException("NDK llvm-readelf is missing for host $host.")
        val root = File(nativeLibraryRoot.get())
        var verified = 0

        for (abi in listOf("arm64-v8a", "x86_64")) {
            val abiRoot = root.resolve(abi)
            if (!abiRoot.isDirectory) continue
            for (library in abiRoot.walkTopDown().filter { it.isFile && it.extension == "so" }) {
                val process = ProcessBuilder(readelf.absolutePath, "-lW", library.absolutePath)
                    .redirectErrorStream(true)
                    .start()
                val output = process.inputStream.bufferedReader(Charsets.UTF_8).use { it.readText() }
                val exitCode = process.waitFor()
                if (exitCode != 0) throw GradleException("Could not inspect ${library.name} with llvm-readelf: $output")

                val loadAlignments = output.lineSequence().mapNotNull { line ->
                    val columns = line.trim().split(Regex("\\s+"))
                    if (columns.firstOrNull() == "LOAD") columns.lastOrNull()?.removePrefix("0x")?.toLongOrNull(16) else null
                }.toList()
                if (loadAlignments.isEmpty()) throw GradleException("No ELF LOAD segments found in ${library.name}.")
                val invalid = loadAlignments.firstOrNull { it < 16384L }
                if (invalid != null) {
                    throw GradleException("${library.name} is not compatible with 16 KiB pages (LOAD alignment: $invalid bytes).")
                }
                verified++
            }
        }

        if (verified == 0) throw GradleException("No 64-bit Android native libraries found under ${root.absolutePath}.")
        logger.lifecycle("Verified 16 KiB LOAD alignment for $verified Android native libraries.")
    }
}

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.plugin.compose")
}

val appVersionName = "22"
val appVersionCode = 22
val releaseApkBaseName = "FWDTT"

val localProperties = Properties()
val localPropertiesFile = rootProject.file("local.properties")
if (localPropertiesFile.exists()) {
    localProperties.load(localPropertiesFile.inputStream())
}

fun buildConfigString(value: String): String =
    "\"" + value.replace("\\", "\\\\").replace("\"", "\\\"") + "\""

val wdttPlusDomain = localProperties.getProperty("WDTT_PLUS_DOMAIN")
    ?.trim()
    ?.trimEnd('/')
    ?.takeIf { it.isNotBlank() }
    ?: "wdttplus.ru"
val remoteActionPreview = providers.gradleProperty("REMOTE_ACTION_PREVIEW")
    .orNull
    ?.toBooleanStrictOrNull()
    ?: false
val releaseKeystoreProperty = localProperties.getProperty("KEYSTORE_FILE")
    ?.trim()
    .orEmpty()
val releaseKeystoreFile = when {
    releaseKeystoreProperty.startsWith("..") ->
        rootDir.resolve(releaseKeystoreProperty.removePrefix("../"))
    releaseKeystoreProperty.isNotBlank() -> file(releaseKeystoreProperty)
    else -> null
}
val releaseCredentialsComplete =
    listOf("KEYSTORE_PASSWORD", "KEY_ALIAS", "KEY_PASSWORD")
        .all { !localProperties.getProperty(it).isNullOrBlank() }
val localReleaseAuditRequired = rootProject.file("release.keystore").exists()
val localReleaseAudit = rootProject.file("release-audit")
val localClientModeProperties = Properties()
val localClientModeFile = rootProject.file(".codex-local/android-build/client-mode.properties")
if (localClientModeFile.isFile) {
    localClientModeProperties.load(localClientModeFile.inputStream())
}
val localReleaseLike = localClientModeProperties.getProperty("release_like")
    ?.trim()
    ?.toBooleanStrictOrNull()
    ?: false
val localDiagnostics = localClientModeProperties.getProperty("diagnostics")
    ?.trim()?.toBooleanStrictOrNull() ?: false
// High-volume per-path measurements are opt-in even in local diagnostic builds.
val transportDiagnostics = localDiagnostics && providers.gradleProperty("TRANSPORT_METRICS")
    .map { it.toBooleanStrict() }.getOrElse(false)

android {
    namespace = "com.wdtt.plus"
    compileSdk = 36

    defaultConfig {
        applicationId = "com.wdtt.plus"
        minSdk = 28
        targetSdk = 35
        versionCode = 22
        versionName = appVersionName
        buildConfigField("String", "MOD_RELEASE_DATE", "\"06.12.2026\"")
        buildConfigField("boolean", "TRANSPORT_DIAGNOSTICS", transportDiagnostics.toString())
        buildConfigField("String", "WDTT_PLUS_DOMAIN", buildConfigString(wdttPlusDomain))
        manifestPlaceholders["wdttPlusDomain"] = wdttPlusDomain
        manifestPlaceholders["appLabel"] = "FWDTT"

        testInstrumentationRunner = "androidx.test.runner.AndroidJUnitRunner"
        vectorDrawables {
            useSupportLibrary = true
        }

        ndk {
            abiFilters.addAll(listOf("arm64-v8a", "armeabi-v7a", "x86_64"))
        }
    }

    splits {
        abi {
            isEnable = true
            reset()
            include("arm64-v8a", "armeabi-v7a", "x86_64")
            isUniversalApk = true
        }
    }

    signingConfigs {
        create("release") {
            if (releaseKeystoreFile?.isFile == true) {
                storeFile = releaseKeystoreFile
                storePassword = localProperties.getProperty("KEYSTORE_PASSWORD")
                keyAlias = localProperties.getProperty("KEY_ALIAS")
                keyPassword = localProperties.getProperty("KEY_PASSWORD")
            }
            enableV1Signing = true
            enableV2Signing = true
            enableV3Signing = true
        }
    }

    buildTypes {
        getByName("debug") {
            applicationIdSuffix = ".preview"
            versionNameSuffix = "-preview"
            manifestPlaceholders["appLabel"] = "FWDTT Preview"
            buildConfigField("boolean", "REMOTE_ACTION_PREVIEW", remoteActionPreview.toString())
        }
        getByName("release") {
            buildConfigField("boolean", "REMOTE_ACTION_PREVIEW", "false")
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(
                getDefaultProguardFile("proguard-android-optimize.txt"),
                "proguard-rules.pro"
            )
            if (releaseKeystoreFile?.isFile == true) {
                signingConfig = signingConfigs.getByName("release")
            }
        }
        create("preview") {
            initWith(getByName("release"))
            if (!localReleaseLike) {
                versionNameSuffix = "-preview-ui2"
            }
            manifestPlaceholders["appLabel"] =
                if (localReleaseLike) "FWDTT" else "FWDTT Preview"
            buildConfigField("boolean", "REMOTE_ACTION_PREVIEW", (!localReleaseLike).toString())
            signingConfig = signingConfigs.getByName("release")
        }
    }

    packaging {
        jniLibs {
            useLegacyPackaging = true
        }
        resources {
            excludes += "/META-INF/{AL2.0,LGPL2.1}"
            excludes += "/META-INF/INDEX.LIST"
            excludes += "/META-INF/DEPENDENCIES"
        }
    }

    buildFeatures {
        compose = true
        buildConfig = true
    }

    lint {
        checkReleaseBuilds = true
        abortOnError = true
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    sourceSets {
        getByName("main") {
            jniLibs.setSrcDirs(listOf("src/main/jniLibs"))
        }
        val privateAdapterTests = rootProject.file(".codex-local/android-vk-release-tests")
        if (privateAdapterTests.isDirectory) {
            getByName("test") { kotlin.directories.add(privateAdapterTests.absolutePath) }
        }
    }
}

val verifyReleaseConfiguration =
    tasks.register<VerifyReleaseConfiguration>("verifyReleaseConfiguration") {
        keystorePath.set(releaseKeystoreFile?.absolutePath.orEmpty())
        credentialsComplete.set(releaseCredentialsComplete)
        productionDomain.set(wdttPlusDomain == "wdttplus.ru")
        releaseAuditRequired.set(localReleaseAuditRequired)
        releaseAuditPath.set(localReleaseAudit.absolutePath)
    }

tasks.matching { it.name == "preReleaseBuild" }.configureEach {
    dependsOn(verifyReleaseConfiguration)
}

tasks.withType<Test>().configureEach {
    maxParallelForks = 2
}

val goClientDir = rootProject.layout.projectDirectory.dir("go_client")
val jniLibsDir = layout.projectDirectory.dir("src/main/jniLibs")
val serverAssetFile = layout.projectDirectory.file("src/main/assets/server")
val protocolCoresRoot = rootProject.layout.projectDirectory.dir("protocol_cores")
val protocolCoreAbiDirs = listOf("arm64-v8a", "armeabi-v7a", "x86_64")
tasks.register<VerifyProtocolCoreLibraries>("syncProtocolCoreLibraries") {
    group = "build"
    description = "Verifies protocol_cores/layout.json libraries exist for every ABI used by the tunnel service."
    protocolCoresPath.set(protocolCoresRoot.asFile.absolutePath)
    supportedAbis.set(protocolCoreAbiDirs)
    protocolCoreFiles.from(protocolCoresRoot)
}
tasks.matching {
    it.name == "mergeReleaseNativeLibs" || (it.name.startsWith("merge") && it.name.endsWith("NativeLibs"))
}.configureEach {
    dependsOn("syncProtocolCoreLibraries")
}
tasks.matching {
    it.name.startsWith("merge") && it.name.endsWith("JniLibFolders")
}.configureEach {
    dependsOn("buildNativeClient", "syncProtocolCoreLibraries")
}
val operatingSystem = System.getProperty("os.name").lowercase()
val architecture = System.getProperty("os.arch").lowercase()
val defaultAndroidSdk = when {
    operatingSystem.contains("win") -> System.getenv("LOCALAPPDATA")?.let { File(it, "Android/Sdk") }
    operatingSystem.contains("mac") -> File(System.getProperty("user.home"), "Library/Android/sdk")
    else -> File(System.getProperty("user.home"), "Android/Sdk")
}
val androidSdkDir = localProperties.getProperty("sdk.dir")
    ?: System.getenv("ANDROID_HOME")
    ?: System.getenv("ANDROID_SDK_ROOT")
    ?: defaultAndroidSdk?.takeIf(File::isDirectory)?.absolutePath

val selectedNdkHostTags = when {
    operatingSystem.contains("win") -> listOf("windows-x86_64")
    operatingSystem.contains("mac") && architecture in setOf("aarch64", "arm64") ->
        listOf("darwin-arm64", "darwin-x86_64")
    operatingSystem.contains("mac") -> listOf("darwin-x86_64", "darwin-arm64")
    else -> listOf("linux-x86_64", "linux-aarch64")
}

tasks.register<BuildAndroidNativeClient>("buildNativeClient") {
    group = "build"
    description = "Builds Android libclient.so binaries from go_client sources."
    goClientPath.set(goClientDir.asFile.absolutePath)
    androidSdkPath.set(androidSdkDir.orEmpty())
    ndkHostTags.set(selectedNdkHostTags)
    compilerSuffix.set(if (operatingSystem.contains("win")) ".cmd" else "")
    nativeLibrariesDirectory.set(jniLibsDir)
    goSources.from(fileTree(goClientDir.asFile) {
        include("**/*.go", "go.mod", "go.sum")
    })
    goSources.from(fileTree(rootProject.file("pathprobe")) { include("**/*.go", "go.mod") })
}

val verify16KbNativeLibraries = tasks.register<Exec>("verify16KbNativeLibraries") {
    enabled = !operatingSystem.contains("win")
    group = "verification"
    description = "Verifies 16 KiB LOAD alignment for every 64-bit Android native library."
    dependsOn("mergeReleaseNativeLibs")

    val mergedNativeLibs = layout.buildDirectory.dir(
        "intermediates/merged_native_libs/release/mergeReleaseNativeLibs/out/lib"
    )
    inputs.dir(mergedNativeLibs)

    commandLine(
        "bash",
        "-lc",
        """
            set -euo pipefail
            lib_root="${'$'}1"
            sdk_dir="${'$'}2"
            readelf_bin="$(command -v readelf || true)"
            if [ -z "${'$'}readelf_bin" ] && [ -n "${'$'}sdk_dir" ]; then
                readelf_bin="$(ls -d "${'$'}sdk_dir"/ndk/*/toolchains/llvm/prebuilt/linux-x86_64/bin/llvm-readelf 2>/dev/null | sort -V | tail -n 1)"
            fi
            if [ -z "${'$'}readelf_bin" ] || [ ! -x "${'$'}readelf_bin" ]; then
                echo "readelf is required to verify Android native page alignment." >&2
                exit 1
            fi
            found=0
            for abi in arm64-v8a x86_64; do
                abi_dir="${'$'}lib_root/${'$'}abi"
                [ -d "${'$'}abi_dir" ] || continue
                while IFS= read -r -d '' library; do
                    found=1
                    while IFS= read -r alignment; do
                        value=${'$'}((alignment))
                        if [ "${'$'}value" -lt 16384 ]; then
                            echo "Native library is not compatible with 16 KiB pages: ${'$'}library (LOAD align=${'$'}alignment)" >&2
                            exit 1
                        fi
                    done < <("${'$'}readelf_bin" -lW "${'$'}library" | awk '${'$'}1 == "LOAD" { print ${'$'}NF }')
                done < <(find "${'$'}abi_dir" -type f -name '*.so' -print0)
            done
            if [ "${'$'}found" -ne 1 ]; then
                echo "No 64-bit Android native libraries found under ${'$'}lib_root." >&2
                exit 1
            fi
            echo "All 64-bit Android native libraries use 16 KiB-compatible LOAD alignment."
        """.trimIndent(),
        "bash",
        mergedNativeLibs.get().asFile.absolutePath,
        androidSdkDir.orEmpty(),
    )
}

val verify16KbNativeLibrariesOnWindows = tasks.register<VerifyAndroidNativeAlignment>("verify16KbNativeLibrariesOnWindows") {
    group = "verification"
    description = "Verifies 16 KiB LOAD alignment using the installed Windows NDK."
    dependsOn("mergeReleaseNativeLibs")
    val mergedNativeLibs = layout.buildDirectory.dir(
        "intermediates/merged_native_libs/release/mergeReleaseNativeLibs/out/lib"
    )
    androidSdkPath.set(androidSdkDir.orEmpty())
    nativeLibraryRoot.set(mergedNativeLibs.get().asFile.absolutePath)
    ndkHostTags.set(selectedNdkHostTags)
    nativeLibraries.from(fileTree(mergedNativeLibs) { include("**/*.so") })
}

tasks.matching { it.name == "packageRelease" }.configureEach {
    dependsOn(if (operatingSystem.contains("win")) verify16KbNativeLibrariesOnWindows else verify16KbNativeLibraries)
}

tasks.matching {
    it.name == "mergeReleaseNativeLibs" || (it.name.startsWith("merge") && it.name.endsWith("NativeLibs"))
}.configureEach {
    dependsOn("syncProtocolCoreLibraries", "buildNativeClient")
}

val repositoryRoot = rootProject.layout.projectDirectory.asFile
val versionSynchronizationFiles = listOf(
    "server-installer/compatibility-contract.env",
    "app/build.gradle.kts",
    "server.go",
    "app/src/main/assets/deploy.sh",
    "server-installer/install.sh",
    "server-installer/README.md",
    "app/src/main/java/com/wdtt/plus/ui/ServerUpdateSafety.kt",
    "windows/src/Fwdtt.Admin/ServerDeploy.cs",
    "CHANGELOG.md"
).map(repositoryRoot::resolve)

val verifyVersionSynchronization = tasks.register<VerifyVersionSynchronization>("verifyVersionSynchronization") {
    group = "verification"
    description = "Fails when Android, wdtt-server, installers, or the release changelog use different versions."
    repositoryPath.set(repositoryRoot.absolutePath)
    versionFiles.from(versionSynchronizationFiles)
}

tasks.register<Exec>("buildServerAsset") {
    group = "build"
    description = "Builds the Linux wdtt-server binary embedded into Android deploy assets."
    dependsOn(verifyVersionSynchronization)
    workingDir(repositoryRoot)

    inputs.files(fileTree(rootProject.layout.projectDirectory.asFile) {
        include("*.go", "go.mod", "go.sum")
        exclude("build/**", "app/**", "go_client/**")
    })
    inputs.files(fileTree(rootProject.file("pathprobe")) { include("**/*.go", "go.mod") })
    outputs.file(serverAssetFile)

    environment("GOOS", "linux")
    environment("GOARCH", "amd64")
    environment("CGO_ENABLED", "0")
    executable("go")
    args(
        "build", "-buildvcs=false", "-trimpath", "-ldflags=-s -w",
        "-o", serverAssetFile.asFile.absolutePath, "."
    )
}

tasks.matching {
    it.name.startsWith("merge") && it.name.endsWith("Assets")
}.configureEach {
    dependsOn("buildServerAsset")
}

// Native artifacts remain ordered only, so ordinary source-only lint does not
// build them. The standalone installer is intentionally never an Android asset.
tasks.matching { it.name.contains("Lint", ignoreCase = true) }.configureEach {
    mustRunAfter("buildServerAsset", "buildNativeClient")
}

val nameReleaseApks = tasks.register<Exec>("nameReleaseApks") {
    group = "build"
    description = "Copies release APKs to filenames with app name and version."
    dependsOn("packageRelease")

    val releaseDir = layout.buildDirectory.dir("outputs/apk/release")
    val namedReleaseDir = layout.buildDirectory.dir("outputs/apk/release/named")
    val variants = listOf("universal", "arm64-v8a", "armeabi-v7a", "x86_64")

    inputs.files(variants.map { abi -> releaseDir.map { it.file("app-$abi-release.apk") } })
    outputs.files(variants.map { abi -> namedReleaseDir.map { it.file("$releaseApkBaseName-v$appVersionName-$abi-release.apk") } })

    commandLine(
        "bash",
        "-lc",
        """
            set -euo pipefail
            release_dir="${'$'}1"
            named_dir="${'$'}2"
            app_name="${'$'}3"
            version="${'$'}4"
            cursor="${'$'}named_dir"
            while [ "${'$'}cursor" != / ]; do
                [ ! -L "${'$'}cursor" ] || exit 2
                cursor="$(dirname "${'$'}cursor")"
            done
            mkdir -p "${'$'}named_dir"
            for abi in universal arm64-v8a armeabi-v7a x86_64; do
                cp "${'$'}release_dir/app-${'$'}abi-release.apk" "${'$'}named_dir/${'$'}app_name-v${'$'}version-${'$'}abi-release.apk"
            done
            # Удаляем только старые стандартные имена после копирования всего
            # нового набора. Прочие файлы, ссылки и готовый релиз не затрагиваются.
            for abi in universal arm64-v8a armeabi-v7a x86_64; do
                current="${'$'}app_name-v${'$'}version-${'$'}abi-release.apk"
                for old in "${'$'}named_dir/${'$'}app_name"-v*-"${'$'}abi"-release.apk; do
                    [ -f "${'$'}old" ] && [ ! -L "${'$'}old" ] || continue
                    name="${'$'}{old##*/}"
                    number="${'$'}{name#"${'$'}app_name-v"}"
                    number="${'$'}{number%"-${'$'}abi-release.apk"}"
                    [[ "${'$'}number" =~ ^[0-9]+${'$'} ]] || continue
                    [ "${'$'}name" = "${'$'}current" ] || rm -- "${'$'}old"
                done
            done
        """.trimIndent(),
        "bash",
        releaseDir.get().asFile.absolutePath,
        namedReleaseDir.get().asFile.absolutePath,
        releaseApkBaseName,
        appVersionName
    )
}

if (operatingSystem.contains("win")) {
    nameReleaseApks.configure {
        commandLine("cmd", "/c", "exit", "0")
        doFirst {
            val releaseDir = layout.buildDirectory.dir("outputs/apk/release").get().asFile
            val namedDir = layout.buildDirectory.dir("outputs/apk/release/named").get().asFile
            if (!namedDir.isDirectory && !namedDir.mkdirs()) {
                throw GradleException("Could not create release APK output directory: $namedDir")
            }
            for (abi in listOf("universal", "arm64-v8a", "armeabi-v7a", "x86_64")) {
                val source = releaseDir.resolve("app-$abi-release.apk")
                val target = namedDir.resolve("$releaseApkBaseName-v$appVersionName-$abi-release.apk")
                if (!source.isFile) throw GradleException("Release APK missing: $source")
                source.copyTo(target, overwrite = true)
            }
        }
    }
}

val serverInstallerReleaseScript = rootProject.file("server-installer/release_bundle.sh")

val invalidateGithubReleaseArtifacts = tasks.register<Exec>("invalidateGithubReleaseArtifacts") {
    group = "distribution"
    description = "Removes any previous GitHub-ready set before a new release build starts."
    workingDir(rootProject.layout.projectDirectory.asFile)
    commandLine(serverInstallerReleaseScript.absolutePath, "invalidate")
}

val prepareGithubReleaseArtifacts = tasks.register<Exec>("prepareGithubReleaseArtifacts") {
    group = "distribution"
    description = "After a successful audited release build, creates one verified GitHub upload set."
    dependsOn(invalidateGithubReleaseArtifacts, "assembleRelease", "auditReleaseApks")
    workingDir(rootProject.layout.projectDirectory.asFile)
    commandLine(serverInstallerReleaseScript.absolutePath, "prepare")
    mustRunAfter("auditReleaseApks")
}

val verifyGithubReleaseArtifacts = tasks.register<Exec>("verifyGithubReleaseArtifacts") {
    group = "verification"
    description = "Read-only verification of every APK and the standalone server archive."
    workingDir(rootProject.layout.projectDirectory.asFile)
    commandLine(serverInstallerReleaseScript.absolutePath, "verify")
    mustRunAfter(prepareGithubReleaseArtifacts)
}

val auditReleaseApks = tasks.register<Exec>("auditReleaseApks") {
    group = "verification"
    description = "Runs the configured local source and APK publication audit."
    dependsOn(nameReleaseApks)
    enabled = localReleaseAuditRequired

    val namedReleaseDir = layout.buildDirectory.dir("outputs/apk/release/named").get().asFile
    val variants = listOf("universal", "arm64-v8a", "armeabi-v7a", "x86_64")
    val releaseApks = variants.map { abi ->
        namedReleaseDir.resolve("$releaseApkBaseName-v$appVersionName-$abi-release.apk")
    }
    inputs.files(releaseApks)
    commandLine(
        listOf(
            localReleaseAudit.absolutePath,
            rootDir.absolutePath,
        ) + releaseApks.map(File::getAbsolutePath)
    )
}

tasks.matching { it.name == "assembleRelease" }.configureEach {
    mustRunAfter(invalidateGithubReleaseArtifacts)
    finalizedBy(auditReleaseApks)
}

nameReleaseApks.configure {
    mustRunAfter(invalidateGithubReleaseArtifacts)
}

// During GitHub bundle preparation the invalidation task is part of the graph.
// Make it the first task unconditionally: Gradle may otherwise schedule shared
// pre-build tasks before tasks whose names explicitly contain "Release".
tasks.configureEach {
    if (name != "invalidateGithubReleaseArtifacts") {
        mustRunAfter(invalidateGithubReleaseArtifacts)
    }
}

dependencies {
    implementation("com.squareup.okhttp3:okhttp:4.12.0")
    implementation("androidx.webkit:webkit:1.13.0")
    testImplementation("com.squareup.okhttp3:mockwebserver:4.12.0")
    implementation("androidx.core:core-ktx:1.15.0")
    implementation(platform("androidx.compose:compose-bom:2024.12.01"))
    implementation("androidx.compose.ui:ui")
    implementation("androidx.compose.ui:ui-graphics")
    implementation("androidx.compose.ui:ui-tooling-preview")
    debugImplementation("androidx.compose.ui:ui-tooling")
    implementation("androidx.compose.foundation:foundation")
    implementation("androidx.compose.material3:material3")
    implementation("androidx.compose.material:material-icons-extended")
    implementation("androidx.activity:activity-compose:1.9.3")
    implementation("androidx.browser:browser:1.9.0")
    implementation("androidx.lifecycle:lifecycle-runtime-ktx:2.8.7")
    implementation("androidx.lifecycle:lifecycle-runtime-compose:2.8.7")
    implementation("androidx.lifecycle:lifecycle-viewmodel-compose:2.8.7")
    implementation("androidx.datastore:datastore-preferences:1.1.1")
    implementation("com.wireguard.android:tunnel:1.0.20260102")
    implementation("com.github.mwiede:jsch:2.28.7")
    implementation("org.bouncycastle:bcprov-jdk18on:1.85.2")
    implementation("com.journeyapps:zxing-android-embedded:4.3.0")
    implementation("com.google.zxing:core:3.5.4")
    testImplementation("junit:junit:4.13.2")
    testImplementation("org.json:json:20260522")
}
