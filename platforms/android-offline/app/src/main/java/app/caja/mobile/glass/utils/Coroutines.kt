package app.caja.mobile.glass.utils

import kotlinx.coroutines.android.awaitFrame as awaitAndroidFrame

suspend fun awaitFrame() {
    awaitAndroidFrame()
}
