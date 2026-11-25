<?php
// ==========================================
// KEYCE CODE - Test d'exécution PHP
// ==========================================

echo "=== [KEYCE CODE] Test d'exécution PHP ===\n";
echo "Version PHP : " . PHP_VERSION . "\n";
echo "Système : " . PHP_OS . "\n";

$data = ["statut" => "ok", "moteur" => "Zend Engine", "ide" => "KEYCE CODE"];
echo "Donnees JSON : " . json_encode($data) . "\n";

echo "SUCCES : Le script PHP s'est execute avec succes dans KEYCE CODE !\n";
