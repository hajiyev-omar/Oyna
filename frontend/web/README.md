# Oyna web

```
npm ci
npm run dev      # http://localhost:5173
```

Sign-in needs the API on the address from `.env.development` (`VITE_API_URL`). `npm run build` reads `.env.production` instead: create it before a deploy. In Development the SMS code is printed in the API log.
Admin panel: `/admin/login`.
