import React from 'react';
import ReactDOM from 'react-dom/client';
import { BrowserRouter } from 'react-router-dom';
import App from './App';
import { AuthProvider } from './auth/AuthContext';
import { useLang } from './i18n';
import './index.css';

/** Re-mounts the screens when the language changes so every text is translated. */
function LangRoot() {
  const lang = useLang();
  return <App key={lang} />;
}

ReactDOM.createRoot(document.getElementById('root')!).render(
  <React.StrictMode>
    <BrowserRouter>
      <AuthProvider>
        <LangRoot />
      </AuthProvider>
    </BrowserRouter>
  </React.StrictMode>
);
