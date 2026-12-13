# Ideal Farm - Stage 20: local account gateway

Python 3.10+ standard library only. Localhost test, not production. No payment integration.

Run on Windows:

```powershell
python -B D:\IdealFarm\OnlineServer\server.py --build D:\IdealFarm_WebBuilds\LocalBeta_20261213_184635_245 --db D:\IdealFarm_OnlineData\accounts.sqlite3 --port 8766
```

Open http://127.0.0.1:8766/ (not localhost or 8765). Ctrl+C stops it. Database persists.
The Unity build is unchanged. Account records and sessions are server-side; gameplay, inventory, and money are still client-local. Account-specific game URL and different port may start a fresh browser save. No old save migration, cloud save, multiplayer, password recovery, email verification, production HTTPS or production abuse protection. Do not publish this server on the Internet or use real passwords/payments. Account DB and any SQLite WAL files are outside Git. The same browser session applies across tabs. Logout does not stop already loaded offline game code.

To verify the gateway, from OnlineServer run `python -B -m unittest -v test_server`.
