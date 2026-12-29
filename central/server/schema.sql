CREATE TABLE IF NOT EXISTS devices(
 id uuid PRIMARY KEY, ticket text, expires timestamptz, credential text, revoked boolean NOT NULL DEFAULT false,
 name text NOT NULL, version text, seen timestamptz, company text, location text, asset text, registered timestamptz DEFAULT now());
CREATE TABLE IF NOT EXISTS scans(
 device uuid REFERENCES devices, id uuid, at timestamptz NOT NULL, received timestamptz DEFAULT now(),
 summary jsonb NOT NULL, payload jsonb NOT NULL, PRIMARY KEY(device,id));
CREATE INDEX IF NOT EXISTS latest ON scans(device,at DESC);
CREATE INDEX IF NOT EXISTS scan_dates ON scans(at DESC);
CREATE TABLE IF NOT EXISTS audit(at timestamptz DEFAULT now(), actor text,event text, target text);
CREATE TABLE IF NOT EXISTS prices(component text PRIMARY KEY, inr numeric(15,2));
CREATE TABLE IF NOT EXISTS purchases(device uuid REFERENCES devices, component text, fy int, priority int, confirmed boolean, reason text, PRIMARY KEY(device,component,fy));
CREATE TABLE IF NOT EXISTS alarms(device uuid REFERENCES devices, kind text, active boolean, changed timestamptz DEFAULT now(), PRIMARY KEY(device,kind));
CREATE TABLE IF NOT EXISTS outbox(id bigserial PRIMARY KEY, device uuid, kind text, active boolean, created timestamptz DEFAULT now(),sent timestamptz);
CREATE TABLE IF NOT EXISTS computer_bindings(
 sid text PRIMARY KEY, device uuid UNIQUE NOT NULL REFERENCES devices(id));
