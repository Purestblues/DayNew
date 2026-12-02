package com.daynew.app.focus

import android.util.AtomicFile
import kotlinx.serialization.Serializable
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import java.io.File

/** Stored under noBackupFilesDir: never exported, backed up, or synced with task data. */
internal class FocusRuntimeStore(directory: File) {
    private val file = AtomicFile(File(directory, "focus-runtime.json"))
    private val json = Json { ignoreUnknownKeys = true; encodeDefaults = true }

    @Serializable
    private data class Runtime(val session: FocusSession? = null)

    fun load(): FocusSession? {
        if (!file.baseFile.exists() && !File(file.baseFile.path + ".bak").exists()) return null
        return file.openRead().bufferedReader().use { json.decodeFromString<Runtime>(it.readText()).session }
    }

    fun save(session: FocusSession?) {
        val output = file.startWrite()
        try {
            output.write(json.encodeToString(Runtime(session)).toByteArray(Charsets.UTF_8))
            file.finishWrite(output)
        } catch (failure: Exception) {
            file.failWrite(output)
            throw failure
        }
    }
}
