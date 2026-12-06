package com.mealtrace.mealtrace_mobile

import android.app.Activity
import android.content.ActivityNotFoundException
import android.content.Intent
import io.flutter.embedding.android.FlutterActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel
import java.io.IOException
import kotlin.concurrent.thread

class MainActivity : FlutterActivity() {
    private data class ReportSave(val bytes: ByteArray, val result: MethodChannel.Result)
    private var pendingReport: ReportSave? = null

    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)
        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "mealtrace/report_files")
            .setMethodCallHandler { call, result ->
                if (call.method != "save") {
                    result.notImplemented()
                    return@setMethodCallHandler
                }
                val bytes = call.argument<ByteArray>("bytes")
                val name = call.argument<String>("name")
                val mime = call.argument<String>("mimeType")
                val extension = when (mime) {
                    "application/pdf" -> ".pdf"
                    "text/csv" -> ".csv"
                    else -> null
                }
                if (pendingReport != null || bytes == null || bytes.isEmpty() ||
                    bytes.size > 16 * 1024 * 1024 || name == null || extension == null ||
                    !name.matches(Regex("[A-Za-z0-9-]{1,100}\\.[a-z]{3}")) || !name.endsWith(extension)
                ) {
                    result.error("INVALID_REPORT", "Invalid report file", null)
                    return@setMethodCallHandler
                }
                pendingReport = ReportSave(bytes, result)
                try {
                    startActivityForResult(Intent(Intent.ACTION_CREATE_DOCUMENT).apply {
                        addCategory(Intent.CATEGORY_OPENABLE)
                        type = mime
                        putExtra(Intent.EXTRA_TITLE, name)
                    }, saveReportRequest)
                } catch (_: ActivityNotFoundException) {
                    pendingReport = null
                    result.error("PICKER_UNAVAILABLE", "No document picker", null)
                }
            }
    }

    override fun onActivityResult(requestCode: Int, resultCode: Int, data: Intent?) {
        super.onActivityResult(requestCode, resultCode, data)
        if (requestCode != saveReportRequest) return
        val report = pendingReport ?: return
        pendingReport = null
        val target = data?.data
        if (resultCode != Activity.RESULT_OK || target == null) {
            report.result.success(false)
            return
        }
        thread(name = "mealtrace-report-export") {
            val saved = try {
                contentResolver.openOutputStream(target, "w")?.use { it.write(report.bytes) } != null
            } catch (_: IOException) {
                false
            } catch (_: SecurityException) {
                false
            }
            runOnUiThread {
                if (saved) report.result.success(true)
                else report.result.error("WRITE_FAILED", "Unable to write the report", null)
            }
        }
    }

    private companion object {
        const val saveReportRequest = 7806
    }
}
