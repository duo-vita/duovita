import type { CapacitorConfig } from '@capacitor/cli';

/**
 * Native shell configuration.
 *
 * IMPORTANT: `appId` is a PLACEHOLDER. DuoVita has not been assigned a bundle identifier yet.
 * Replace it with an approved reverse-DNS identifier before any store submission or device
 * signing; no signing secrets belong in this repository.
 */
const config: CapacitorConfig = {
  appId: 'app.duovita.client',
  appName: 'DuoVita',
  webDir: 'dist',
  backgroundColor: '#faf7f2',
  server: {
    androidScheme: 'https'
  },
  plugins: {
    SplashScreen: {
      launchShowDuration: 0
    }
  }
};

export default config;
