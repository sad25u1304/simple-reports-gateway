#!/bin/sh
set -eu
dir=${TLS_DIR:-/etc/nginx/tls}
mkdir -p "$dir"
if [ ! -s "$dir/localhost.key" ] || [ ! -s "$dir/localhost.crt" ] || ! openssl x509 -in "$dir/localhost.crt" -noout -checkend 86400; then
  umask 077
  openssl req -x509 -newkey rsa:2048 -nodes -days 365 -sha256 \
    -subj '/CN=localhost' -addext 'subjectAltName=DNS:localhost,DNS:gateway,IP:127.0.0.1' \
    -addext 'basicConstraints=critical,CA:FALSE' -addext 'keyUsage=critical,digitalSignature,keyEncipherment' \
    -addext 'extendedKeyUsage=serverAuth' -addext 'subjectKeyIdentifier=hash' \
    -keyout "$dir/localhost.key.new" -out "$dir/localhost.crt.new"
  mv "$dir/localhost.key.new" "$dir/localhost.key"
  mv "$dir/localhost.crt.new" "$dir/localhost.crt"
  chmod 644 "$dir/localhost.crt"
fi
