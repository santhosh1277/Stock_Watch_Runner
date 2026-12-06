import { defineConfig, loadEnv } from 'vite';

export default defineConfig(({ mode }) => {
  const { STOCKWATCH_API_TARGET = 'http://localhost:5140' } = loadEnv(mode, '.', 'STOCKWATCH_');
  const proxy = { '/api': { target: STOCKWATCH_API_TARGET, changeOrigin: true } };
  return { server: { proxy }, preview: { proxy } };
});
