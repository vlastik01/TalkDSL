plugins {
    kotlin("multiplatform") version "2.0.0"
}

kotlin {
    jvm()
    sourceSets {
        val commonMain by getting {
            dependencies {
                implementation(project("../interop/KotlinSyncEngine")) // KotlinSyncEngine
            }
        }
    }
}
