# Web dashboard

A browser dashboard for live router stats, built with React 19, TypeScript and Vite.
It is a work in progress and does not show router data yet. It will get its data from the
[backend](../backend), not from the router directly.

Planned views: network stats, history, and router controls (power off, block a client).

## Run

You need Node.js and npm.

```powershell
npm install
npm run dev
```

The dev server runs at `http://localhost:5173`, the origin the backend allows through CORS.

## Scripts

| Command | What it does |
| --- | --- |
| `npm run dev` | Start the Vite dev server |
| `npm run build` | Type-check and build to `dist/` |
| `npm run preview` | Serve the built app |
| `npm run lint` | Lint with Oxlint (`.oxlintrc.json`) |
