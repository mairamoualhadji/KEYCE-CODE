#include <iostream>
#include <vector>
#include <numeric>

int main() {
    std::cout << "=== [KEYCE CODE] Test d/execution C++ ===" << std::endl;
    std::cout << "Norme : C++ Moderne (G++)" << std::endl;
    
    std::vector<int> valeurs = {10, 20, 30, 40};
    int total = std::accumulate(valeurs.begin(), valeurs.end(), 0);
    
    std::cout << "Calcul STL : Somme = " << total << std::endl;
    std::cout << "SUCCES : Le programme C++ s/est compile et execute avec succes dans KEYCE CODE !" << std::endl;
    return 0;
}
