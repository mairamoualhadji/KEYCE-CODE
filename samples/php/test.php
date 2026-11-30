<?php
// ==========================================
// KEYCE CODE - Test dzssxX'execution PHP
// ==========================================

echo "=== [KEYCE CODE] Test d'execution PHP ===\n";
echo "Version PHP : " . PHP_VERSION . "\n";
echo "Systeme : " . PHP_OS . "\n";

$data = ["statut" => "ok", "moteur" => "Zend Engine", "ide" => "KEYCE CODE"];
echo "Donnees JSON : " . json_encode($data) . "\n";

echo "SUCCES : Le script PHP s'est execute avec succes dans KEYCE CODE !\n";
