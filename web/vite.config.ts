import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'
import { quasar, transformAssetUrls } from '@quasar/vite-plugin'
import { viteSingleFile } from 'vite-plugin-singlefile'

export default defineConfig({
  // 单文件产物用相对引用，便于宿主挂到子路径（如 /rulecraft/designer）时正常加载
  base: './',
  plugins: [
    vue({
      template: { transformAssetUrls },
    }),
    quasar({ sassVariables: false }),
    viteSingleFile(),
  ],
  server: {
    fs: {
      allow: ['..'],
    },
  },
  build: {
    target: 'es2022',
    cssCodeSplit: false,
    assetsInlineLimit: 100_000_000,
    chunkSizeWarningLimit: 5000,
  },
})
