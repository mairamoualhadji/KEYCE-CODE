# ==========================================
# KEYCE CODE - Test d'exécution Python
# ==========================================
import sys
import platform

print("=== [KEYCE CODE] Test d'execution Python ===")
print(f"Version Python : {platform.python_version()}")
print(f"Système d'exploitation : {platform.system()} {platform.release()}")

# Calcul simple
nombres = [1, 2, 3, 4, 5]
total = sum(nombres)
print(f"Calcul : somme de {nombres} = {total}")

reponse = input("Entrez votre nom dans la barre d'entree en bas : ")
print(f"Bonjour, {reponse} ! Felicitations, Python fonctionne parfaitement !")

print("SUCCES : Le script Python s'est execute avec succes dans KEYCE CODE !")
