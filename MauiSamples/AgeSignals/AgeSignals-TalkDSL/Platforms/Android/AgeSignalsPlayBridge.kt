package com.talkdsl.generated

import com.google.android.gms.common.api.ApiException
import com.google.android.gms.tasks.Tasks
import com.google.android.play.agesignals.AgeSignalsManagerFactory
import com.google.android.play.agesignals.AgeSignalsRequest
import com.google.android.play.agesignals.AgeSignalsResult
import com.google.android.play.agesignals.model.AgeSignalsVerificationStatus
import com.google.android.play.agesignals.testing.FakeAgeSignalsManager
import java.util.concurrent.ExecutionException
import java.util.concurrent.TimeUnit

/**
 * Play Age Signals bridge for TalkDSL Android.
 * Matches MAUI AgeSignalService.Android UseFakeForTesting = true by default.
 * Set [useFakeForTesting] = false to call the live Play Store service.
 */
object AgeSignalsPlayBridge {
    // Same default as MauiSamples/AgeSignals/Services/AgeSignalService.Android.cs
    @JvmField
    var useFakeForTesting: Boolean = true

    @JvmStatic
    fun checkAgeSignals(): Map<String, Any?> {
        val ctx = TalkDSLAndroid.hostContext
            ?: return fail("Unable to get Android context")
        return try {
            val manager = if (useFakeForTesting) {
                createFakeManager()
            } else {
                AgeSignalsManagerFactory.create(ctx)
            }
            val request = AgeSignalsRequest.builder().build()
            val result = Tasks.await(manager.checkAgeSignals(request), 30, TimeUnit.SECONDS)
            val status = result.userStatus()?.toInt() ?: AgeSignalsVerificationStatus.UNKNOWN
            val ageLower = result.ageLower()?.toInt()
            val ageUpper = result.ageUpper()?.toInt()
            val installId = result.installId().orEmpty()
            val source = if (useFakeForTesting) "fake" else "play"
            when (status) {
                AgeSignalsVerificationStatus.VERIFIED -> mapOf(
                    "ok" to true,
                    "declined" to false,
                    "userStatus" to "VERIFIED",
                    "minAge" to 18,
                    "maxAge" to null,
                    "method" to "GooglePlay",
                    "installId" to installId,
                    "error" to "",
                    "source" to source
                )
                AgeSignalsVerificationStatus.SUPERVISED -> mapOf(
                    "ok" to true,
                    "declined" to false,
                    "userStatus" to "SUPERVISED",
                    "minAge" to (ageLower ?: 0),
                    "maxAge" to ageUpper,
                    "method" to "GooglePlay",
                    "installId" to installId,
                    "error" to "",
                    "source" to source
                )
                AgeSignalsVerificationStatus.SUPERVISED_APPROVAL_PENDING -> mapOf(
                    "ok" to false,
                    "declined" to false,
                    "userStatus" to "SUPERVISED_APPROVAL_PENDING",
                    "minAge" to ageLower,
                    "maxAge" to ageUpper,
                    "method" to "GooglePlay",
                    "installId" to installId,
                    "error" to "Parent approval is pending for significant changes",
                    "source" to source
                )
                AgeSignalsVerificationStatus.SUPERVISED_APPROVAL_DENIED -> mapOf(
                    "ok" to false,
                    "declined" to true,
                    "userStatus" to "SUPERVISED_APPROVAL_DENIED",
                    "minAge" to ageLower,
                    "maxAge" to ageUpper,
                    "method" to "GooglePlay",
                    "installId" to installId,
                    "error" to "Parent denied approval for significant changes",
                    "source" to source
                )
                AgeSignalsVerificationStatus.UNKNOWN -> fail(
                    "Age verification status unknown.\n" +
                        "User may not be verified or supervised in applicable jurisdictions.\n" +
                        "Ask user to visit Play Store to resolve their status.",
                    source
                )
                else -> fail(
                    "Age signals not available for this user.\n" +
                        "User may not be in an applicable jurisdiction.",
                    source
                )
            }
        } catch (ex: ExecutionException) {
            fail(mapError(ex.cause ?: ex), if (useFakeForTesting) "fake" else "play")
        } catch (ex: Throwable) {
            fail(mapError(ex), if (useFakeForTesting) "fake" else "play")
        }
    }

    /**
     * MAUI CreateFakeAgeSignalsManager — VERIFIED adult (18+) scenario.
     * Note: AAR constants are VERIFIED=0 (MAUI C# sample switch used 1 incorrectly).
     */
    private fun createFakeManager(): FakeAgeSignalsManager {
        val fake = FakeAgeSignalsManager()
        val verified = AgeSignalsResult.builder()
            .setUserStatus(AgeSignalsVerificationStatus.VERIFIED)
            .build()
        fake.setNextAgeSignalsResult(verified)
        return fake
    }

    private fun fail(message: String, source: String = if (useFakeForTesting) "fake" else "play"): Map<String, Any?> =
        mapOf(
            "ok" to false,
            "declined" to false,
            "userStatus" to "",
            "minAge" to null,
            "maxAge" to null,
            "method" to "GooglePlay",
            "installId" to "",
            "error" to message,
            "source" to source
        )

    private fun mapError(error: Throwable): String {
        if (error is ApiException) {
            return when (error.statusCode) {
                -1 -> "Play Age Signals API not available.\nThe Play Store version may be outdated.\nAsk user to update Google Play Store."
                -2 -> "Google Play Store not found.\nAsk user to install or enable Play Store."
                -3 -> "Network error.\nCheck internet connection and try again."
                -6 -> "Google Play Services not found.\nAsk user to install, update, or enable Play Services."
                -9 -> "Cannot bind to Play Store service.\nAsk user to update Play Store and try again."
                -100 -> "Internal error occurred.\nPlease try again later."
                else -> "Age Signals API error (code ${error.statusCode}): ${error.message}"
            }
        }
        return "Age Signals API error: ${error.message ?: error.javaClass.simpleName}"
    }
}
