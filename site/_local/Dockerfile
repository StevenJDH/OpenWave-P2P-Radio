# syntax=docker/dockerfile:1

# This file is part of OpenWave P2P Radio <https://github.com/StevenJDH/OpenWave-P2P-Radio>.
# Copyright (C) 2026-2027 Steven Jenkins De Haro.
#
# OpenWave P2P Radio is free software: you can redistribute it and/or modify
# it under the terms of the GNU General Public License as published by
# the Free Software Foundation, either version 3 of the License, or
# (at your option) any later version.
#
# OpenWave P2P Radio is distributed in the hope that it will be useful,
# but WITHOUT ANY WARRANTY; without even the implied warranty of
# MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
# GNU General Public License for more details.
#
# You should have received a copy of the GNU General Public License
# along with OpenWave P2P Radio.  If not, see <http://www.gnu.org/licenses/>.

# USAGE: From the repository root, run make start-site and open http://localhost:4000/.

FROM ruby:3.4-alpine

# Keep the Linux bundle, lockfile and generated _site outside the read-only source mount.
WORKDIR /srv/jekyll
COPY Gemfile ./

# Compile native gems, remove the build tools, and give Jekyll write access to _site.
RUN apk add --no-cache libstdc++ \
    && apk add --no-cache --virtual .build-deps g++ make openssl-dev \
    && gem install bundler \
    && bundle install \
    && apk del .build-deps \
    && rm -rf "$GEM_HOME/cache" \
    && addgroup -S jekyll \
    && adduser -S -G jekyll jekyll \
    && install -d -o jekyll -g jekyll _site

USER jekyll:jekyll
RUN bundle exec jekyll --version

# The site mount has no .git directory. Let the service worker use site.time.
ENV JEKYLL_BUILD_REVISION=""

EXPOSE 4000 35729

# Using CMD approach because it makes it easier to override the command (e.g., to run 'bundle exec jekyll doctor').
CMD ["bundle", "exec", "jekyll", "serve", "--source", "/srv/site", "--host", "0.0.0.0", \
    "--livereload", "--force_polling", "--verbose"]