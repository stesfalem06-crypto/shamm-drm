plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
    id("app.cash.paparazzi")
}

android {
    namespace = "com.shammapps.xama"
    compileSdk = 34

    defaultConfig {
        applicationId = "com.shammapps.xama"
        minSdk = 24
        targetSdk = 34
        versionCode = 31
        versionName = "0.5.24"
        ndk {
            abiFilters += listOf("arm64-v8a", "armeabi-v7a")
        }
    }

    buildTypes {
        release {
            isDebuggable = false
            isMinifyEnabled = true
            isShrinkResources = true
            // Obfuscation + shrinking (part of the "maximum effort" anti-tamper
            // request) - see proguard-rules.pro for the DRM-specific rules.
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
        }
    }

    buildFeatures {
        // Used by the About screen to show the version name.
        buildConfig = true
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    kotlinOptions {
        jvmTarget = "17"
    }

    // libshamm_crypto.so (built by crypto-core's GitHub Actions job) is
    // dropped into src/main/jniLibs/<abi>/ automatically before this module
    // builds - see .github/workflows/build-xama.yml.
    sourceSets {
        getByName("main") {
            jniLibs.srcDirs("src/main/jniLibs")
        }
    }

    externalNativeBuild {
        cmake {
            path = file("src/main/cpp/CMakeLists.txt")
        }
    }
}

dependencies {
    implementation("androidx.core:core-ktx:1.13.1")
    implementation("androidx.appcompat:appcompat:1.7.0")
    implementation("androidx.viewpager2:viewpager2:1.1.0")
    implementation("androidx.recyclerview:recyclerview:1.3.2")
    implementation("com.google.android.material:material:1.12.0")
    implementation("androidx.cardview:cardview:1.0.0")

    // ExoPlayer (via the current Media3 artifact name) - the base for a
    // fast, stable player; we hook our decrypting DataSource into it rather
    // than reimplementing video playback/decoding from scratch.
    implementation("androidx.media3:media3-exoplayer:1.4.1")
    implementation("androidx.media3:media3-ui:1.4.1")
    implementation("androidx.media3:media3-common:1.4.1")
    // Background audio playback + media notification (MediaSessionService).
    implementation("androidx.media3:media3-session:1.4.1")
    implementation("androidx.media3:media3-decoder:1.4.1")
    implementation("androidx.media3:media3-extractor:1.4.1")

    // Root/tamper detection library (maintained, widely used, permissive license)
    implementation("com.scottyab:rootbeer-lib:0.1.0")

    implementation("com.google.code.gson:gson:2.11.0")
    testImplementation("junit:junit:4.13.2")
    testImplementation("com.google.code.gson:gson:2.11.0")
    implementation("com.google.zxing:core:3.5.3")
    implementation("com.journeyapps:zxing-android-embedded:4.3.0") { isTransitive = false }
}
