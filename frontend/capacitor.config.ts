import type { CapacitorConfig } from '@capacitor/cli';

// Set FARMOPS_ALLOW_HTTP=1 while testing against a server without HTTPS. Release builds should talk to HTTPS only.
const allowHttp = process.env['FARMOPS_ALLOW_HTTP'] === '1';

const config: CapacitorConfig = {
  appId: 'com.farmops.app',
  appName: 'FarmOps',
  webDir: 'dist/frontend/browser',
  server: { androidScheme: 'https', cleartext: allowHttp },
  android: { allowMixedContent: allowHttp },
  plugins: {
    SplashScreen: { launchShowDuration: 800, backgroundColor: '#ffffff' },
  },
};

export default config;
