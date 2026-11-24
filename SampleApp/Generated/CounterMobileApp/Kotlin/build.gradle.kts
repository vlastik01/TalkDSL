plugins {
    kotlin("jvm") version "2.2.21"
    application
}

repositories {
    mavenCentral()
}

java {
    sourceCompatibility = JavaVersion.VERSION_21
    targetCompatibility = JavaVersion.VERSION_21
}

tasks.withType<org.jetbrains.kotlin.gradle.tasks.KotlinCompile>().configureEach {
    compilerOptions {
        jvmTarget.set(org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_21)
    }
}

sourceSets {
    main {
        kotlin {
            srcDir(".")
            exclude("*.kts")
            srcDir("../../../../interop/KotlinSyncEngine/src/commonMain/kotlin") // KotlinSyncEngine
        }
    }
}

application {
    mainClass.set("com.smallsharp.generated.MainKt")
}
