package com.novasound.app.ui

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.fadeIn
import androidx.compose.foundation.layout.*
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.ui.Modifier
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.systemBars
import androidx.compose.ui.unit.dp
import com.novasound.app.model.Screen
import com.novasound.app.state.AppState
import com.novasound.app.ui.components.BottomNav
import com.novasound.app.ui.components.MiniPlayer
import com.novasound.app.ui.screens.*
import com.novasound.app.ui.theme.AppBackground

/** App shell: background + active screen + mini-player + bottom nav, with the
 *  full-screen Now Playing layered over everything. */
@Composable
fun RootScreen(state: AppState) {
    val ui by state.ui.collectAsState()

    Box(Modifier.fillMaxSize()) {
        AppBackground()

        Column(
            Modifier
                .fillMaxSize()
                .windowInsetsPadding(WindowInsets.systemBars),
        ) {
            Box(Modifier.weight(1f).fillMaxWidth()) {
                when (ui.screen) {
                    Screen.HOME -> HomeScreen(state, ui)
                    Screen.SEARCH -> SearchScreen(state, ui)
                    Screen.RADIO -> RadioScreen(state, ui)
                    Screen.LIBRARY -> LibraryScreen(state, ui)
                    Screen.SOURCES -> SourcesScreen(state, ui)
                    Screen.PLAYLIST -> PlaylistDetailScreen(state, ui)
                    Screen.SETTINGS -> SettingsScreen(state, ui)
                    Screen.EQUALIZER -> EqualizerScreen(state, ui)
                }
            }

            Column(
                Modifier.padding(horizontal = 12.dp, vertical = 6.dp),
                verticalArrangement = Arrangement.spacedBy(8.dp),
            ) {
                ui.current?.let { MiniPlayer(state, it) }
                BottomNav(state, ui.screen)
            }
        }

        AnimatedVisibility(
            visible = ui.showNowPlaying,
            enter = slideInVertically(initialOffsetY = { it }) + fadeIn(),
        ) {
            NowPlayingScreen(state, ui)
        }
    }
}
