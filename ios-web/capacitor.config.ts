import type { CapacitorConfig } from '@capacitor/cli';

const config: CapacitorConfig = {
  appId: 'com.daynew.ios',
  appName: '日新',
  webDir: 'dist',
  ios: {
    contentInset: 'never',
    backgroundColor: '#12151C',
    preferredContentMode: 'mobile',
    allowsLinkPreview: false,
  },
  plugins: {
    CapacitorHttp: {
      enabled: true,
    },
  },
};

export default config;
