FROM nginx:1.28-alpine
RUN apk add --no-cache openssl
COPY conf/nginx.conf /etc/nginx/nginx.conf
COPY conf /etc/nginx/demo
COPY web/ /usr/share/nginx/html/
COPY tls.sh /docker-entrypoint.d/15-demo-tls.sh
RUN chmod +x /docker-entrypoint.d/15-demo-tls.sh
