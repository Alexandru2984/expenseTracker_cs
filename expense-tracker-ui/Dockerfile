# Build stage
FROM node:24-alpine@sha256:deb5d6677935319519001805859a80efb24b45a7e9e291f574809f3b938eba6f AS build
ARG VCS_REF=unknown
ENV BUILD_REVISION=$VCS_REF
WORKDIR /app

COPY package.json package-lock.json ./
RUN npm ci --ignore-scripts

COPY . ./
RUN npm run build

# Distribution stage — thin Alpine image holding compiled assets.
# In production, docker-compose uses this as a one-shot init container to
# populate the Nginx static directory (see deploy.md).
FROM alpine:3.25@sha256:deacde40308b959536d03736c06b3d40e090189155a25fe244ec5c606cf9dc2e
COPY --from=build /app/dist /app/dist
CMD ["sh", "-c", "cp -r /app/dist/. ${DEST:-/srv} && echo 'UI assets copied.'"]

