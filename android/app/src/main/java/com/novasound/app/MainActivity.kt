package com.novasound.app

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.lifecycle.viewmodel.compose.viewModel
import com.novasound.app.state.AppState
import com.novasound.app.ui.RootScreen
import com.novasound.app.ui.theme.NovaSoundTheme

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        setContent {
            NovaSoundTheme {
                val state: AppState = viewModel()
                RootScreen(state)
            }
        }
    }
}
