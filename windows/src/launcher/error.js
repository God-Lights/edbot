"use strict";
const query = new URLSearchParams(location.search);
document.getElementById("url").textContent = query.get("url") || "";
document.getElementById("desc").textContent = query.get("desc") || "";
const game = window.commanderGame;
document.getElementById("retry").addEventListener("click", () => game?.retry());
document.getElementById("back").addEventListener("click", () => game?.back());
